(() => {
  const strings = {
    en: {brandName:"Rafeeq",language:"العربية",switchTheme:"Switch theme",welcomeEyebrow:"Good grows when we grow it together",welcomeTitle:"A little help can open a whole new path.",welcomeDescription:"Meet trusted community projects, follow their progress, and see how every contribution is used.",welcomeNote:"Care, transparency, and shared purpose.",welcomeFooter:"Small acts. Lasting impact.",loginEyebrow:"Welcome back",loginTitle:"Sign in to Rafeeq",loginDescription:"Use your email and password to continue.",emailLabel:"Email address",emailPlaceholder:"you@example.com",passwordLabel:"Password",rememberMe:"Remember me",forgotPassword:"Forgot password?",signIn:"Sign in",noAccount:"New to Rafeeq?",createAccount:"Create an account",secureNote:"Your account role is securely assigned to your account.",footerText:"A community of care, built together.",dashboardEyebrow:"Your Rafeeq space",dashboardTitle:"Welcome",dashboardRedirect:"Opening your role dashboard…",signOut:"Sign out",registerTitle:"Create your Rafeeq account",registerEyebrow:"Join the community",registerDescription:"Choose the account type that matches how you will take part.",nameLabel:"Full name",accountType:"Account type",donorRole:"Donor",orgRole:"Organization Manager",passwordHint:"Use at least 12 characters with upper and lower case, a number, and a symbol.",alreadyAccount:"Already have an account?",backToSignIn:"← Back to sign in",forgotTitle:"Reset your password",forgotEyebrow:"Account recovery",forgotDescription:"Enter your account email. If it is verified, we will send a reset link.",sendReset:"Send reset link",resetTitle:"Choose a new password",resetEyebrow:"Account recovery",newPassword:"New password",resetPassword:"Reset password",verifyTitle:"Verify your email",verifyEyebrow:"One last step",verifyWorking:"Checking your verification link…",sessionError:"Your session could not be loaded. Please sign in again.",logoutError:"Sign out failed. Please try again.",invalidForm:"Please check the form and try again.",networkError:"Could not reach the service. Make sure the API is running."},
    ar: {brandName:"رفيق",language:"English",switchTheme:"تبديل المظهر",welcomeEyebrow:"يزداد الخير حين نصنعه معًا",welcomeTitle:"مساعدة بسيطة قد تفتح طريقًا جديدًا.",welcomeDescription:"اكتشف مشروعات مجتمعية موثوقة، وتابع تقدمها، واعرف كيف يُستخدم كل تبرع.",welcomeNote:"عطاء وشفافية وهدف مشترك.",welcomeFooter:"خطوات صغيرة، وأثر يدوم.",loginEyebrow:"مرحبًا بعودتك",loginTitle:"سجّل الدخول إلى رفيق",loginDescription:"أدخل بريدك الإلكتروني وكلمة المرور للمتابعة.",emailLabel:"البريد الإلكتروني",emailPlaceholder:"you@example.com",passwordLabel:"كلمة المرور",rememberMe:"تذكرني",forgotPassword:"هل نسيت كلمة المرور؟",signIn:"تسجيل الدخول",noAccount:"جديد في رفيق؟",createAccount:"أنشئ حسابًا",secureNote:"يُعيّن دور حسابك بأمان ضمن النظام.",footerText:"مجتمع من العطاء نبنيه معًا.",dashboardEyebrow:"مساحتك في رفيق",dashboardTitle:"\u0645\u0631\u062d\u0628\u0627\u064b",dashboardRedirect:"\u064a\u062c\u0631\u064a \u0641\u062a\u062d \u0644\u0648\u062d\u0629 \u0627\u0644\u062a\u062d\u0643\u0645 \u0627\u0644\u062e\u0627\u0635\u0629 \u0628\u0643...",signOut:"تسجيل الخروج",registerTitle:"إنشاء حساب رفيق",registerEyebrow:"انضم إلى المجتمع",registerDescription:"اختر نوع الحساب المناسب لمشاركتك.",nameLabel:"الاسم الكامل",accountType:"نوع الحساب",donorRole:"متبرع",orgRole:"مدير جمعية",passwordHint:"استخدم 12 حرفًا على الأقل مع حرف كبير وصغير ورقم ورمز.",alreadyAccount:"لديك حساب بالفعل؟",backToSignIn:"← العودة لتسجيل الدخول",forgotTitle:"إعادة تعيين كلمة المرور",forgotEyebrow:"استعادة الحساب",forgotDescription:"أدخل بريدك الإلكتروني. سنرسل رابط الاستعادة إذا كان الحساب مؤكدًا.",sendReset:"إرسال رابط الاستعادة",resetTitle:"اختر كلمة مرور جديدة",resetEyebrow:"استعادة الحساب",newPassword:"كلمة المرور الجديدة",resetPassword:"إعادة تعيين كلمة المرور",verifyTitle:"تأكيد البريد الإلكتروني",verifyEyebrow:"خطوة أخيرة",verifyWorking:"جارٍ التحقق من رابط التأكيد…",sessionError:"تعذر تحميل جلستك. يرجى تسجيل الدخول مجددًا.",logoutError:"تعذر تسجيل الخروج. حاول مرة أخرى.",invalidForm:"يرجى مراجعة البيانات والمحاولة مجددًا.",networkError:"تعذر الاتصال بالخدمة. تأكد من تشغيل الخادم."}
  };
  const lang = localStorage.getItem("rafeeq-language") || "en";
  let theme = localStorage.getItem("rafeeq-theme") || "light";
  function applyLanguage(next) {
    const selected = strings[next] ? next : "en";
    localStorage.setItem("rafeeq-language", selected);
    document.documentElement.lang = selected;
    document.title = document.title.replace(/Rafeeq/g, selected === "ar" ? "\u0631\u0641\u064a\u0642" : "Rafeeq");
    document.documentElement.dir = selected === "ar" ? "rtl" : "ltr";
    document.querySelectorAll("a.brand").forEach(link => link.setAttribute("aria-label", selected === "ar" ? "\u0631\u0641\u064a\u0642\u060c \u0627\u0644\u0635\u0641\u062d\u0629 \u0627\u0644\u0631\u0626\u064a\u0633\u064a\u0629" : "Rafeeq home"));
    document.querySelectorAll("[data-i18n]").forEach(node => { const value = strings[selected][node.dataset.i18n]; if (value) node.textContent = value; });
    document.querySelectorAll("[data-i18n-placeholder]").forEach(node => { const value = strings[selected][node.dataset.i18nPlaceholder]; if (value) node.placeholder = value; });
    document.querySelectorAll("[data-language-switch]").forEach(button => { button.textContent = strings[selected].language; button.setAttribute("aria-label", strings[selected].language); });
    document.querySelectorAll("[data-theme-switch]").forEach(button => button.setAttribute("aria-label", strings[selected].switchTheme));
    window.dispatchEvent(new CustomEvent("rafeeq-language-changed", {detail:{language:selected}}));
  }
  function applyTheme(next) {
    theme = next === "dark" ? "dark" : "light";
    document.documentElement.dataset.theme = theme;
    localStorage.setItem("rafeeq-theme", theme);
    document.querySelectorAll("[data-theme-icon]").forEach(icon => { icon.textContent = theme === "dark" ? "☀" : "☾"; });
  }
  document.addEventListener("DOMContentLoaded", () => {
    applyLanguage(lang); applyTheme(theme);
    document.querySelectorAll("[data-language-switch]").forEach(button => button.addEventListener("click", () => applyLanguage(document.documentElement.lang === "en" ? "ar" : "en")));
    document.querySelectorAll("[data-theme-switch]").forEach(button => button.addEventListener("click", () => applyTheme(theme === "light" ? "dark" : "light")));
  });
  window.Rafeeq = {
    strings:() => strings[document.documentElement.lang] || strings.en,
    t(key) { return (strings[document.documentElement.lang] || strings.en)[key] || key; },
    addTranslations(english, arabic) { Object.assign(strings.en, english); Object.assign(strings.ar, arabic); },
    async api(path, options={}) {
      const method=(options.method||"GET").toUpperCase();
      const headers={"Accept":"application/json",...(options.headers||{})};
      if(options.body!==undefined)headers["Content-Type"]="application/json";
      if(!["GET","HEAD","OPTIONS"].includes(method)){
        const csrf=await fetch(`${this.apiBase}/api/auth/csrf`,{credentials:"include"});
        if(!csrf.ok)throw new Error(this.t("serviceUnavailable"));
        headers["X-CSRF-TOKEN"]=(await csrf.json()).requestToken;
      }
      const response=await fetch(`${this.apiBase}${path}`,{...options,method,headers,credentials:"include",body:options.body===undefined?undefined:JSON.stringify(options.body)});
      const type=response.headers.get("content-type")||"";
      const data=type.includes("json")?await response.json():null;
      if(!response.ok){const detail=data?.errors?Object.values(data.errors).flat().join(" "):data?.message||data?.title;throw new Error(detail||this.t("requestFailed"));}
      return data;
    },
    setMessage(id, message, success=false) {const node=document.getElementById(id); if(node){node.textContent=message;node.classList.toggle("success",success);}},
    money(value){return new Intl.NumberFormat(document.documentElement.lang==="ar"?"ar-EG":"en-EG",{style:"currency",currency:"EGP",maximumFractionDigits:2}).format(Number(value||0));},
    date(value){return new Intl.DateTimeFormat(document.documentElement.lang==="ar"?"ar-EG":"en-EG",{dateStyle:"medium"}).format(new Date(value));},
    apiBase:localStorage.getItem("rafeeq-api-base")||"https://localhost:7292"
  };
})();
