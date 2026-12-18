import base64
import json
import os
import pathlib
import sys
import time
import urllib.error
import urllib.request

ROOT = pathlib.Path(__file__).resolve().parents[1]
OUTPUT = ROOT / ".browser-verification"
OUTPUT.mkdir(exist_ok=True)
BASE = "http://127.0.0.1:4444"


def request(method, path, body=None):
    data = None if body is None else json.dumps(body).encode("utf-8")
    req = urllib.request.Request(BASE + path, data=data, method=method, headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=45) as response:
            raw = response.read()
    except urllib.error.HTTPError as error:
        raw = error.read()
        raise RuntimeError(f"WebDriver {method} {path} returned HTTP {error.code}: {raw[:300]!r}")
    return json.loads(raw) if raw else {}


def wait_for(test, label, seconds=20):
    until = time.monotonic() + seconds
    while time.monotonic() < until:
        if test():
            return
        time.sleep(0.3)
    raise RuntimeError(f"Timed out waiting for {label}.")


def main():
    accounts = json.loads(os.environ.get("RAFEEQ_BROWSER_TEST_CREDENTIALS", "{}"))
    expected_roles = {
        "admin@rafeeq.test": ("Admin", "/admin/dashboard.html"),
        "donor@rafeeq.test": ("Donor", "/donor/dashboard.html"),
        "organization@rafeeq.test": ("Organization Manager", "/organization/dashboard.html"),
        "finance@rafeeq.test": ("Finance Manager", "/finance/dashboard.html"),
    }
    if set(accounts) != set(expected_roles):
        raise RuntimeError("The protected Development account set is incomplete.")
    role_filter = os.environ.get("RAFEEQ_FIREFOX_ROLE_FILTER", "").strip()

    session = request("POST", "/session", {"capabilities": {"alwaysMatch": {
        "browserName": "firefox",
        "acceptInsecureCerts": True,
        "moz:firefoxOptions": {"args": ["-headless"], "prefs": {"media.autoplay.default": 5}},
    }}})
    sid = session["value"]["sessionId"]
    prefix = f"/session/{sid}"

    def command(method, suffix, data=None):
        return request(method, prefix + suffix, data).get("value")

    def script(source, args=None):
        return command("POST", "/execute/sync", {"script": source, "args": args or []})

    def navigate(url):
        command("POST", "/url", {"url": url})

    def viewport(width, height):
        command("POST", "/window/rect", {"x": 0, "y": 0, "width": width, "height": height})
        time.sleep(0.2)

    def state():
        return script("return JSON.stringify({route:location.pathname,title:document.title,text:document.body?.innerText||'',main:!!document.querySelector('main'),lang:document.documentElement.lang,dir:document.documentElement.dir,theme:document.documentElement.dataset.theme,width:innerWidth,scrollWidth:document.documentElement.scrollWidth});")

    def snapshot(name):
        encoded = command("GET", "/screenshot")
        (OUTPUT / f"firefox-{name}.png").write_bytes(base64.b64decode(encoded))

    def set_mode(language, theme):
        current = json.loads(state())
        if current["lang"] != language:
            script("document.querySelector('[data-language-switch]')?.click()")
        current = json.loads(state())
        if current["theme"] != theme:
            script("document.querySelector('[data-theme-switch]')?.click()")
        expected_dir = "rtl" if language == "ar" else "ltr"
        wait_for(lambda: (lambda s: s["lang"] == language and s["dir"] == expected_dir and s["theme"] == theme)(json.loads(state())), f"{language}/{expected_dir}/{theme} mode")

    def inspect_route(label, expected_route=None):
        for language, theme, suffix in (("en", "light", "en-light"), ("en", "dark", "en-dark"), ("ar", "light", "ar-light"), ("ar", "dark", "ar-dark")):
            set_mode(language, theme)
            for width, height, size in ((1440, 1000, "desktop"), (768, 1024, "tablet"), (390, 844, "mobile")):
                viewport(width, height)
                current = json.loads(state())
                if expected_route and current["route"] != expected_route:
                    raise RuntimeError(f"{label} ended at unexpected route {current['route']}.")
                if not current["main"] or len(current["text"].strip()) < 24:
                    raise RuntimeError(f"{label} rendered incomplete content at {size}.")
                if current["scrollWidth"] > current["width"] + 1:
                    raise RuntimeError(f"{label} overflows horizontally at {size} in {language}/{theme} mode.")
                snapshot(f"{label}-{suffix}-{size}")

    try:
        viewport(1440, 1000)
        guest_routes = [
            ("home", "/", "Rafeeq"),
            ("login", "/login.html", "Sign in"),
            ("registration", "/pages/register.html", "Create"),
            ("forgot-password", "/pages/forgot-password.html", "Reset"),
            ("reset-password", "/pages/reset-password.html?userId=invalid&token=invalid", "password"),
            ("email-verification", "/pages/verify-email.html?userId=invalid&token=invalid", "Verify"),
            ("project-detail", "/project.html?id=1", "Financial transparency"),
            ("group-detail", "/group.html?id=1", "Group"),
        ]
        for label, path, required_text in ([] if role_filter else guest_routes):
            navigate("http://localhost:5500" + path)
            time.sleep(1.0)
            set_mode("en", "light")
            page = json.loads(state())
            if required_text.casefold() not in page["text"].casefold():
                raise RuntimeError(f"{label} did not contain expected user-facing content.")
            if label == "project-detail":
                detail = script("return JSON.stringify({milestones:document.querySelectorAll('.timeline-item').length,media:document.querySelectorAll('.timeline-media img').length,finance:document.body.innerText.toLowerCase().includes('financial transparency')})")
                detail = json.loads(detail)
                if detail["milestones"] < 1 or detail["media"] < 1 or not detail["finance"]:
                    raise RuntimeError("Project details did not show seeded milestones, photo media, and financial transparency.")
            inspect_route(label)
            print(f"PASS Firefox {label}: English/light and Arabic/RTL/dark; 1440, 768, 390 CSS pixel viewports.")

        for email, (role, route) in expected_roles.items():
            if role_filter and role.casefold() != role_filter.casefold():
                continue
            navigate("http://localhost:5500/login.html")
            wait_for(lambda: script("return !!document.querySelector('#login-form')"), "login form")
            script("document.querySelector('#email').value=arguments[0];document.querySelector('#password').value=arguments[1];document.querySelector('#login-form button[type=submit]').click();return true;", [email, accounts[email]])
            wait_for(lambda: json.loads(state())["route"] == route, f"{role} role route", seconds=25)
            content_id = "donor-dashboard-content" if role == "Donor" else "dashboard-content"
            panel_class = "dashboard-panel" if role == "Donor" else "project-section"
            try:
                wait_for(lambda: script(f"return !!document.querySelector('#{content_id} .{panel_class}') && !/loading|جار/i.test(document.querySelector('#{content_id}').innerText)"), f"{role} dashboard data")
            except Exception:
                diagnostics = script(f"return JSON.stringify({{title:document.querySelector('#role-title,#donor-title')?.innerText||'',message:document.querySelector('#role-message')?.innerText||'',content:document.querySelector('#{content_id}')?.innerText?.slice(0,600)||'',api:performance.getEntriesByType('resource').filter(x=>x.name.includes('/api/')).slice(-12).map(x=>({{path:new URL(x.name).pathname,status:x.responseStatus||0,duration:Math.round(x.duration)}}))}})")
                diagnostics = diagnostics.encode("ascii", "backslashreplace").decode("ascii")
                print(f"Firefox {role} dashboard diagnostics: {diagnostics}")
                raise
            inspect_route(role.lower().replace(" ", "-"), route)
            print(f"PASS Firefox {role}: authenticated dashboard, bilingual themes, and 1440/768/390 CSS pixel layouts.")

            if email == "admin@rafeeq.test":
                navigate("http://localhost:5500/pages/dashboard.html")
                wait_for(lambda: json.loads(state())["route"] == route, "role dashboard redirect")
                inspect_route("role-dashboard-redirect", route)
                print("PASS Firefox role dashboard redirect resolves the authenticated Identity role.")

            script("document.querySelector('#logout-button')?.click()")
            time.sleep(0.6)

        if role_filter:
            print(f"PASS Firefox focused role check: {role_filter} authenticated dashboard inspected at all viewport and locale/theme combinations.")
        else:
            print("PASS Firefox: all 13 HTML routes inspected at desktop, tablet, and mobile widths in English/Arabic, LTR/RTL, and Light/Dark combinations.")
    finally:
        try:
            request("DELETE", prefix)
        except Exception:
            pass


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print("FAIL Firefox verification:", str(error).splitlines()[0])
        sys.exit(1)
