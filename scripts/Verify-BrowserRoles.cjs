const fs = require("node:fs");
const credentials = JSON.parse(process.env.RAFEEQ_BROWSER_TEST_CREDENTIALS || "{}");
const accounts = Object.keys(credentials);
if (accounts.length !== 4) throw new Error("The protected test account set is incomplete.");
const roleByEmail = {"admin@rafeeq.test":"Admin","donor@rafeeq.test":"Donor","organization@rafeeq.test":"Organization Manager","finance@rafeeq.test":"Finance Manager"};
const routeByRole = {Admin:"/admin/dashboard.html",Donor:"/donor/dashboard.html","Organization Manager":"/organization/dashboard.html","Finance Manager":"/finance/dashboard.html"};
const pause = ms => new Promise(resolve => setTimeout(resolve, ms));
const screenshotPrefix = process.env.RAFEEQ_BROWSER_SCREENSHOT_PREFIX || "";
const apiBase = process.env.RAFEEQ_BROWSER_API_BASE || "";

(async () => {
  const port = process.env.RAFEEQ_BROWSER_CDP_PORT || "9226";
  const target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json())[0];
  if (!target) throw new Error("The managed Edge debugging target is unavailable.");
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
    fs.writeFileSync(`.browser-verification/${screenshotPrefix}${name}.png`, Buffer.from(result.result.data, "base64"));
  };
  await call("Page.enable"); await call("Runtime.enable");
  await call("Page.setCacheDisabled",{cacheDisabled:true});
  await call("Emulation.setDeviceMetricsOverride", {width:1440, height:1000, deviceScaleFactor:1, mobile:false});

  for (const email of accounts) {
    const role = roleByEmail[email];
    if (!role) throw new Error("A test account has an unexpected email.");
    await call("Page.navigate", {url:"http://localhost:5500/login.html"}); await pause(800);
    if(apiBase){await evaluate("localStorage.setItem('rafeeq-api-base',"+JSON.stringify(apiBase)+")");await call("Page.reload",{ignoreCache:true});await pause(500);}
    await evaluate("if(document.documentElement.lang!=='en')document.querySelector('[data-language-switch]').click();if(document.documentElement.dataset.theme!=='light')document.querySelector('[data-theme-switch]').click()");
    const form = "document.querySelector('#email').value=" + JSON.stringify(email) + ";document.querySelector('#password').value=" + JSON.stringify(credentials[email]) + ";document.querySelector('#login-form').requestSubmit()";
    await evaluate(form);
    let route = "";
    for (let i = 0; i < 35; i++) { await pause(350); route = await evaluate("location.pathname"); if (route === routeByRole[role]) break; }
    if (route !== routeByRole[role]) throw new Error(`Browser sign-in did not reach the expected ${role} dashboard.`);
    await pause(1000);
    const navigation = JSON.parse(await evaluate("JSON.stringify({role:document.body.dataset.userRole,links:Array.from(document.querySelectorAll('#role-sidebar nav a')).map(a=>({href:a.getAttribute('href'),target:a.hash?!!document.getElementById(decodeURIComponent(a.hash.slice(1))):true})),logout:!!document.querySelector('#role-sidebar #logout-button')})"));
    if (navigation.role !== role || navigation.links.length < (role === "Donor" ? 7 : role === "Organization Manager" ? 9 : role === "Finance Manager" ? 6 : 5) || navigation.links.some(link=>!link.target) || !navigation.logout) throw new Error(`Role sidebar navigation or logout target is incomplete for ${role}.`);
    if(role==="Donor"){
      await call("Page.navigate",{url:"http://localhost:5500/donor/explore.html"});await pause(1400);
      const catalog=JSON.parse(await evaluate("JSON.stringify({route:location.pathname,cards:document.querySelectorAll('#project-grid .project-card').length,text:document.querySelector('#project-grid')?.innerText||''})"));
      if(catalog.route!=="/donor/explore.html"||!catalog.cards||/After-School Reading Circle|Community Garden Tools/.test(catalog.text))throw new Error("Donor Explore route did not render approved project data.");
      await call("Page.navigate",{url:"http://localhost:5500/donor/groups.html"});await pause(900);
      if(await evaluate("location.pathname!=='/donor/groups.html'||!document.querySelector('#groups-list')?.innerText"))throw new Error("Donor group donations page did not load its API data.");
      await call("Page.navigate",{url:"http://localhost:5500/donor/dashboard.html"});await pause(800);
      for(const [section,name] of [["donation-history","donation-history"],["profile","account"]]){
        for(const [width,height,mobile,label] of [[1440,1000,false,"desktop"],[768,1024,false,"tablet"],[390,844,true,"mobile"]]){
          await call("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor:1,mobile});
          await call("Page.navigate",{url:`http://localhost:5500/donor/dashboard.html#${section}`});
          let targetReady=false;for(let i=0;i<40;i++){await pause(250);targetReady=await evaluate(`!!document.getElementById(${JSON.stringify(section)})`);if(targetReady)break;}
          if(!targetReady)throw new Error(`Donor ${name} target did not render after dashboard data loaded.`);
          await pause(150);
          const geometry=JSON.parse(await evaluate(`JSON.stringify((()=>{const t=document.getElementById(${JSON.stringify(section)}),m=document.querySelector('main.content-shell'),s=document.querySelector('#role-sidebar'),h=document.querySelector('.site-header'),b=t.getBoundingClientRect(),mr=m.getBoundingClientRect(),sr=s.getBoundingClientRect();return {top:b.top,bottom:b.bottom,viewport:innerHeight,overflow:document.documentElement.scrollWidth>innerWidth,overlap:innerWidth>900?(document.documentElement.dir==='rtl'?mr.right>sr.left+1:mr.left<sr.right-1):false,active:document.querySelector('#role-sidebar nav a.active')?.getAttribute('href'),headerBottom:h.getBoundingClientRect().bottom}})())`));
          if(geometry.overflow||geometry.overlap||geometry.top<0||geometry.top>=geometry.viewport||geometry.bottom<=0||!geometry.active?.endsWith(`#${section}`))throw new Error(`Donor ${name} ${label} hash layout or active navigation failed.`);
          if(label==="desktop"&&geometry.top<geometry.headerBottom-2)throw new Error(`Donor ${name} anchor is obscured by the sticky header.`);
          await screenshot(`donor-${name}-${label}-en-light`);
        }
      }
      await call("Emulation.setDeviceMetricsOverride",{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
    }
    if(role==="Finance Manager"){
      let reportReady=false;for(let i=0;i<35;i++){await pause(300);reportReady=await evaluate("!!document.getElementById('download-financial-report')");if(reportReady)break;}
      if(!reportReady)throw new Error("Finance financial report control did not render from the API-backed dashboard.");
      const report=await evaluate("(async()=>{const original=HTMLAnchorElement.prototype.click;let capturedName='';HTMLAnchorElement.prototype.click=function(){capturedName=this.download};const originalCreate=URL.createObjectURL;URL.createObjectURL=function(blob){window.__rafeeqFinancialCsv=blob.text();return originalCreate.call(this,blob)};document.getElementById('download-financial-report').click();const csv=await window.__rafeeqFinancialCsv;HTMLAnchorElement.prototype.click=original;URL.createObjectURL=originalCreate;return JSON.stringify({name:capturedName,csv})})()");
      const parsedReport=JSON.parse(report);
      if(!parsedReport.name.startsWith("rafeeq-financial-summary-")||!parsedReport.csv.includes('"Mobile Health Visits for Families","19500","18500","1000"'))throw new Error("Finance CSV did not contain the seeded database-backed confirmed, approved, and remaining amounts.");
      console.log("PASS Finance CSV report: seeded donation, approved-expense, and remaining-balance values were exported.");
    }
    await screenshot(`${role.toLowerCase().replaceAll(" ", "-")}-en-light`);
    await evaluate("document.querySelector('[data-language-switch]').click();document.querySelector('[data-theme-switch]').click()"); await pause(1000);
    const state = JSON.parse(await evaluate("JSON.stringify({language:document.documentElement.lang,direction:document.documentElement.dir,theme:document.documentElement.dataset.theme,storedLanguage:localStorage.getItem('rafeeq-language'),storedTheme:localStorage.getItem('rafeeq-theme'),overflow:document.documentElement.scrollWidth>innerWidth,content:document.querySelector('#dashboard-content,#donor-dashboard-content')?.innerText||'',brand:document.querySelector('#role-sidebar .role-sidebar-brand')?.innerText.trim(),headerBrand:document.querySelector('.site-header .brand')?.innerText.trim(),title:document.title})"));
    if (state.language !== "ar" || state.direction !== "rtl" || state.theme !== "dark" || state.storedLanguage !== "ar" || state.storedTheme !== "dark" || state.overflow || state.brand!=="رفيق" || state.headerBrand!=="رفيق" || !state.title.includes("رفيق")) throw new Error(`Arabic RTL brand, dark theme, preference storage, or desktop layout check failed for ${role}.`);
    const sourcesToCheck = role === "Donor" ? ["/js/donor-dashboard.js", "/js/features-i18n.js"] : ["/js/role-dashboard.js", "/js/management-i18n.js", "/js/features-i18n.js"];
    const missingTranslations = await evaluate(`Promise.all(${JSON.stringify(sourcesToCheck)}.map(p=>fetch(p).then(r=>r.text()))).then(sources=>{const keys=new Set();for(const source of sources){for(const match of source.matchAll(/(?:\\.t|\\bt)\\(\\\"([^\\\"]+)\\\"/g))keys.add(match[1]);}return Array.from(keys).filter(key=>window.Rafeeq.t(key)===key);})`);
    if (missingTranslations.length) throw new Error(`Dashboard contains untranslated labels for ${role}: ${missingTranslations.slice(0, 8).join(", ")}.`);
    await screenshot(`${role.toLowerCase().replaceAll(" ", "-")}-ar-dark`);
    await call("Page.reload", {ignoreCache:true}); await pause(650);
    const persisted = JSON.parse(await evaluate("JSON.stringify({route:location.pathname,language:document.documentElement.lang,direction:document.documentElement.dir,theme:document.documentElement.dataset.theme})"));
    if (persisted.route !== routeByRole[role] || persisted.language !== "ar" || persisted.direction !== "rtl" || persisted.theme !== "dark") throw new Error(`Saved language/theme did not persist after reload for ${role}.`);
    await call("Emulation.setDeviceMetricsOverride", {width:390, height:844, deviceScaleFactor:1, mobile:true}); await pause(150);
    if (await evaluate("document.documentElement.scrollWidth>innerWidth")) throw new Error(`Mobile layout overflows horizontally for ${role}.`);
    await evaluate("document.querySelector('#role-sidebar-toggle')?.click()");await pause(100);
    if(await evaluate("!document.body.classList.contains('role-sidebar-open')||document.querySelector('#role-sidebar-toggle')?.getAttribute('aria-expanded')!=='true'"))throw new Error(`Mobile role navigation did not open for ${role}.`);
    await evaluate("document.querySelector('#role-sidebar-backdrop')?.click()");await pause(100);
    if(await evaluate("document.body.classList.contains('role-sidebar-open')"))throw new Error(`Mobile role navigation did not close for ${role}.`);
    await screenshot(`${role.toLowerCase().replaceAll(" ", "-")}-mobile-ar-dark`);
    await call("Emulation.setDeviceMetricsOverride", {width:768, height:1024, deviceScaleFactor:1, mobile:false}); await pause(150);
    if (await evaluate("document.documentElement.scrollWidth>innerWidth")) throw new Error(`Tablet layout overflows horizontally for ${role}.`);
    console.log(`PASS browser ${role}: authenticated page, bilingual RTL state, dark theme, responsive overflow, and preference persistence.`);
    await evaluate("document.querySelector('#logout-button').click()"); await pause(700);
    await call("Page.navigate",{url:"http://localhost:5500/login.html"});await pause(700);
    if(await evaluate(`!document.querySelector('[data-demo-role=${JSON.stringify(role)}]')`))throw new Error(`Development one-click sign-in button is missing for ${role}.`);
    await evaluate(`document.querySelector('[data-demo-role=${JSON.stringify(role)}]').click()`);
    let demoRoute="";for(let i=0;i<35;i++){await pause(350);demoRoute=await evaluate("location.pathname");if(demoRoute===routeByRole[role])break;}
    const demoIdentity=JSON.parse(await evaluate("JSON.stringify({role:document.body.dataset.userRole,route:location.pathname})"));
    if(demoRoute!==routeByRole[role]||demoIdentity.role!==role)throw new Error(`Development one-click authentication failed for ${role}.`);
    await evaluate("document.querySelector('#logout-button').click()");await pause(700);
    if(await evaluate("location.pathname!=='/login.html'"))throw new Error(`Logout after demo sign-in did not return ${role} to login.`);
    console.log(`PASS one-click browser login, dashboard routing, and logout for ${role}.`);
    await call("Emulation.setDeviceMetricsOverride", {width:1440, height:1000, deviceScaleFactor:1, mobile:false});
  }
  socket.close();
  console.log("All four real-browser role checks passed; passwords were suppressed from output and screenshots.");
})().catch(error => { console.error(error.message.split("\n")[0]); process.exit(1); });
