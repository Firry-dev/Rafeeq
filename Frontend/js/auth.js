(() => {
  const api = window.Rafeeq.apiBase;
  async function request(path, body, csrf=true) {
    const headers={"Content-Type":"application/json"};
    if(csrf){const token=await fetch(`${api}/api/auth/csrf`,{credentials:"include"});if(!token.ok)throw new Error(window.Rafeeq.strings().networkError);headers["X-CSRF-TOKEN"]=(await token.json()).requestToken;}
    const response=await fetch(`${api}${path}`,{method:body?"POST":"GET",credentials:"include",headers,body:body?JSON.stringify(body):undefined});
    let data={};try{data=await response.json();}catch{}
    if(!response.ok){const errors=data.errors?Object.values(data.errors).flat().join(" "):data.message;throw new Error(errors||window.Rafeeq.strings().invalidForm);}
    return data;
  }
  const value=id=>document.getElementById(id)?.value.trim()||"";
  function bind(id,messageId,handler){const form=document.getElementById(id);if(form)form.addEventListener("submit",async event=>{event.preventDefault();window.Rafeeq.setMessage(messageId,"");try{await handler();}catch(error){window.Rafeeq.setMessage(messageId,error.message||window.Rafeeq.strings().networkError);}});}
  document.addEventListener("DOMContentLoaded",()=>{
    bind("login-form","login-message",async()=>{const result=await request("/api/auth/login",{email:value("email"),password:value("password"),rememberMe:document.querySelector('[name="rememberMe"]')?.checked||false});location.assign(result.dashboardPath);});
    bind("register-form","register-message",async()=>{const result=await request("/api/auth/register",{fullName:value("fullName"),email:value("registerEmail"),role:value("registerRole"),password:value("registerPassword")});if(result?.dashboardPath){window.Rafeeq.setMessage("register-message",window.Rafeeq.t("registrationSuccess"),true);location.assign(result.dashboardPath);return;}window.Rafeeq.setMessage("register-message",window.Rafeeq.t("registrationCheckEmail"),true);});
    bind("forgot-form","forgot-message",async()=>{await request("/api/auth/forgot-password",{email:value("forgotEmail")});window.Rafeeq.setMessage("forgot-message","If the account exists and is verified, a password reset link has been sent.",true);});
    bind("reset-form","reset-message",async()=>{const params=new URLSearchParams(location.search);await request("/api/auth/reset-password",{email:params.get("email")||"",token:params.get("token")||"",newPassword:value("newPassword")});window.Rafeeq.setMessage("reset-message","Password reset complete.",true);});
    const verify=document.getElementById("verify-message");if(verify){const params=new URLSearchParams(location.search);request(`/api/auth/confirm-email?userId=${encodeURIComponent(params.get("userId")||"")}&token=${encodeURIComponent(params.get("token")||"")}`,undefined,false).then(result=>window.Rafeeq.setMessage("verify-message",result.message,true)).catch(error=>window.Rafeeq.setMessage("verify-message",error.message));}
  });
})();
