const pause = ms => new Promise(resolve => setTimeout(resolve, ms));
const fs = require("node:fs");
 (async () => {
const port = process.env.RAFEEQ_BROWSER_CDP_PORT || "9226";
  const screenshotPrefix = process.env.RAFEEQ_BROWSER_SCREENSHOT_PREFIX || "";
const apiBase = process.env.RAFEEQ_BROWSER_API_BASE || "";
const target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json())[0];
if (!target) throw new Error("Managed browser debugging target is unavailable.");
const socket = new WebSocket(target.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
let sequence = 0;
const pending = new Map();
socket.onmessage = event => {
  const message = JSON.parse(event.data);
  if (message.id && pending.has(message.id)) { pending.get(message.id)(message); pending.delete(message.id); }
};
const call = (method, params = {}) => new Promise(resolve => {
  const id = ++sequence; pending.set(id, resolve); socket.send(JSON.stringify({id, method, params}));
});
const evaluate = async expression => (await call("Runtime.evaluate", {expression, returnByValue:true, awaitPromise:true})).result.result.value;
  const screenshot = async name => {
    const result = await call("Page.captureScreenshot", {format:"png", captureBeyondViewport:false});
    fs.writeFileSync(`.browser-verification/${screenshotPrefix}public-${name}.png`, Buffer.from(result.result.data, "base64"));
  };
await call("Page.enable"); await call("Runtime.enable");
  await call("Network.enable");await call("Network.clearBrowserCookies");
  await call("Page.setCacheDisabled",{cacheDisabled:true});
  await call("Emulation.setDeviceMetricsOverride", {width:1440, height:1000, deviceScaleFactor:1, mobile:false});
  if(apiBase){await call("Page.navigate",{url:"http://localhost:5500/"});await pause(300);await evaluate("localStorage.setItem('rafeeq-api-base',"+JSON.stringify(apiBase)+")");await call("Page.reload",{ignoreCache:true});await pause(300);}

try {
  const seededRoutes=JSON.parse(await evaluate("window.Rafeeq.api('/api/projects').then(async projects=>{for(const project of projects){const details=await window.Rafeeq.api('/api/projects/'+project.projectId);const hasUpdates=details.milestones?.some(m=>m.updates?.some(u=>u.media?.length));if(!hasUpdates)continue;const groups=await window.Rafeeq.api('/api/groups/for-project/'+project.projectId);if(groups.length)return {projectId:project.projectId,groupId:groups[0].groupDonationId};}return null;}).then(x=>JSON.stringify(x))"));
  if(!seededRoutes)throw new Error("No approved seeded project with published media and a shareable group was available for public page verification.");
  const pages = [
    ["home", "/", "Rafeeq"],
    ["login", "/login.html", "Sign in"],
    ["registration", "/pages/register.html", "Create"],
    ["forgot password", "/pages/forgot-password.html", "Reset"],
    ["reset password", "/pages/reset-password.html?userId=invalid&token=invalid", "password"],
    ["email verification", "/pages/verify-email.html?userId=invalid&token=invalid", "Verify"],
    ["project detail", `/project.html?id=${seededRoutes.projectId}`, "Financial transparency"],
    ["group detail", `/group.html?id=${seededRoutes.groupId}`, "Group"],
  ];
  for (const [name, path, expected] of pages) {
    await call("Page.navigate", {url:`http://localhost:5500${path}`});
    await pause(1000);
    await evaluate("if(document.documentElement.lang!=='en')document.querySelector('[data-language-switch]')?.click()"); await pause(150);
    await evaluate("if(document.documentElement.dataset.theme!=='light')document.querySelector('[data-theme-switch]')?.click()"); await pause(100);
    const state = await evaluate(`JSON.stringify({title:document.title,text:document.body.innerText,main:!!document.querySelector('main'),overflow:document.documentElement.scrollWidth>innerWidth})`);
    const page = JSON.parse(state);
    if (!page.main || page.text.length < 40 || !page.text.toLowerCase().includes(expected.toLowerCase()) || page.overflow) throw new Error(`${name} desktop check failed (main=${page.main}, expectedText=${page.text.toLowerCase().includes(expected.toLowerCase())}, overflow=${page.overflow}, title=${page.title}).`);
    if(name==="home"){
      if(await evaluate("!!document.querySelector('#project-grid,.catalog-section,.project-card')"))throw new Error("The public homepage must remain an informational landing page without project cards or catalog data.");
      const hero=JSON.parse(await evaluate("JSON.stringify((()=>{const i=document.querySelector('.landing-hero-photo');return {src:new URL(i?.getAttribute('src')||'',location.href).pathname,loaded:!!i?.complete&&i.naturalWidth>0,alt:i?.alt||''}})())"));
      if(hero.src!=="/assets/helping-hands-hero.jpg"||!hero.loaded||!hero.alt.toLowerCase().includes("hands"))throw new Error("Landing page helping-hands photograph did not load from the approved local asset.");
    }
    await screenshot(`${name.replaceAll(" ", "-")}-en-light-desktop`);
    if (name === "project detail") {
      const data = JSON.parse(await evaluate(`JSON.stringify({milestones:document.querySelectorAll('.timeline-item').length,media:document.querySelectorAll('.timeline-media img').length,financial:document.querySelector('.project-section h2')?.innerText||''})`));
      if (!data.milestones || data.media < 1 || !data.financial.toLowerCase().includes("financial")) throw new Error("Project detail did not render seeded milestones, update media, and financial transparency.");
      console.log(`PASS public project detail: financial transparency, ${data.milestones} milestones, and ${data.media} update media items rendered from API data.`);
      const timelineTop = await evaluate("Math.max(0,(document.querySelector('.timeline')?.getBoundingClientRect().top||0)+scrollY-100)");
      await evaluate(`scrollTo(0,${timelineTop})`); await pause(250); await screenshot("project-milestone-timeline-en-light-desktop");
    } else if (name === "group detail") {
      const data = JSON.parse(await evaluate(`JSON.stringify({title:document.querySelector('main h1')?.innerText||'',share:document.body.innerText.toLowerCase().includes('share')})`));
      if (!data.title) throw new Error("Shareable group detail did not render its seeded group.");
      console.log("PASS public shareable group detail rendered seeded group data.");
    } else {
      console.log(`PASS public/auth page: ${name}.`);
    }
    await evaluate("if(document.documentElement.lang!=='ar')document.querySelector('[data-language-switch]')?.click();if(document.documentElement.dataset.theme!=='dark')document.querySelector('[data-theme-switch]')?.click()"); await pause(250);
    const locale = JSON.parse(await evaluate("JSON.stringify({language:document.documentElement.lang,direction:document.documentElement.dir,theme:document.documentElement.dataset.theme,brand:document.querySelector('.site-header .brand')?.innerText.trim()||document.querySelector('.landing-footer .brand')?.innerText.trim(),title:document.title})"));
    if (locale.language !== "ar" || locale.direction !== "rtl" || locale.theme !== "dark" || locale.brand!=="رفيق" || !locale.title.includes("رفيق")) throw new Error(`${name} did not apply Arabic Rafeeq branding, RTL, and dark mode.`);
    if (await evaluate("document.documentElement.scrollWidth>innerWidth")) throw new Error(`${name} Arabic RTL layout overflows horizontally.`);
    await screenshot(`${name.replaceAll(" ", "-")}-ar-dark-desktop`);
    await call("Emulation.setDeviceMetricsOverride", {width:768, height:1024, deviceScaleFactor:1, mobile:false}); await pause(150);
    if (await evaluate("document.documentElement.scrollWidth>innerWidth")) throw new Error(`${name} tablet layout overflows horizontally.`);
    await screenshot(`${name.replaceAll(" ", "-")}-ar-dark-tablet`);
    await call("Emulation.setDeviceMetricsOverride", {width:390, height:844, deviceScaleFactor:1, mobile:true}); await pause(150);
    if (await evaluate("document.documentElement.scrollWidth>innerWidth")) throw new Error(`${name} mobile layout overflows horizontally.`);
    await screenshot(`${name.replaceAll(" ", "-")}-ar-dark-mobile`);
    await evaluate("if(document.documentElement.lang!=='en')document.querySelector('[data-language-switch]')?.click();if(document.documentElement.dataset.theme!=='light')document.querySelector('[data-theme-switch]')?.click()"); await pause(100);
    if (await evaluate("document.documentElement.scrollWidth>innerWidth")) throw new Error(`${name} English LTR mobile layout overflows horizontally.`);
    await call("Emulation.setDeviceMetricsOverride", {width:1440, height:1000, deviceScaleFactor:1, mobile:false});
  }
  await call("Page.navigate", {url:"http://localhost:5500/pages/dashboard.html"}); await pause(1000);
  const route = await evaluate("location.pathname");
  if (route !== "/login.html") throw new Error("Unauthenticated generic dashboard route did not return to sign-in.");
  console.log("PASS generic dashboard entry safely routes unauthenticated users to sign-in.");
  for(const routePath of ["/donor/explore.html","/donor/groups.html"]){await call("Page.navigate",{url:`http://localhost:5500${routePath}`});await pause(1800);if(await evaluate("location.pathname!=='/login.html'"))throw new Error(`Unauthenticated donor route was not gated: ${routePath}.`);}
  console.log("PASS donor project and group workspaces require an authenticated donor session.");
} finally {
  socket.close();
}
})().catch(error => { console.error(error.message.split("\n")[0]); process.exit(1); });
