document.addEventListener("DOMContentLoaded",async()=>{
  const signIn=document.getElementById("explore-sign-in"),register=document.getElementById("explore-register"),logout=document.getElementById("logout-button"),dashboard=document.getElementById("explore-dashboard");
  try{
    const user=await window.Rafeeq.api("/api/auth/me");
    if(signIn)signIn.hidden=true;if(register)register.hidden=true;
    if(logout)logout.hidden=false;
    if(dashboard){dashboard.hidden=false;dashboard.href=user.dashboardPath||"/login.html";}
  }catch{if(logout)logout.hidden=true;if(dashboard)dashboard.hidden=true;}
  logout?.addEventListener("click",async()=>{
    try{await window.Rafeeq.api("/api/auth/logout",{method:"POST",body:{}});location.assign("/login.html");}
    catch(error){window.Rafeeq.setMessage("catalog-message",error.message);}
  });
});
