document.addEventListener("DOMContentLoaded",async()=>{
  try{const user=await window.Rafeeq.api("/api/auth/me");if(location.pathname!==user.dashboardPath){location.replace(user.dashboardPath);return;}const greeting=document.getElementById("dashboard-greeting");const role=document.getElementById("dashboard-role");const message=document.getElementById("dashboard-message");if(greeting)greeting.textContent=`${window.Rafeeq.strings().dashboardTitle}, ${user.fullName}`;if(role)role.textContent=user.role;if(message)message.textContent=user.email;}
  catch{if(location.pathname!=="/login.html")location.replace("/login.html");}
  document.getElementById("logout-button")?.addEventListener("click",async()=>{try{await window.Rafeeq.api("/api/auth/logout",{method:"POST",body:{}});location.assign("/login.html");}catch{window.Rafeeq.setMessage("dashboard-message",window.Rafeeq.strings().logoutError);}});
});
