document.addEventListener("DOMContentLoaded", async () => {
  const grid=document.getElementById("project-grid");
  let projects=[];
  const escape=value=>String(value??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
  const render=()=>{
    const term=document.getElementById("project-search").value.trim().toLocaleLowerCase();
    const category=document.getElementById("category-filter").value;
    const visible=projects.filter(p=>(!category||String(p.categoryId)===category)&&(!term||`${p.title} ${p.description} ${p.organization}`.toLocaleLowerCase().includes(term)));
    grid.innerHTML=visible.map(p=>{
      const percent=p.targetAmount>0?Math.min(100,p.confirmedDonations*100/p.targetAmount):0;
      return `<article class="project-card"><img loading="lazy" src="${escape(p.coverImageUrl||"/assets/clinic-photo.jpg")}" alt="${escape(p.title)}"><div class="project-card-body"><div class="project-meta"><span class="tag">${escape(p.category)}</span><span>${escape(window.Rafeeq.t(p.projectStatus.toLowerCase()))}</span></div><h3>${escape(p.title)}</h3><p>${escape(p.description)}</p><div class="project-progress"><div class="progress-track" aria-label="${Math.round(percent)}%"><span style="width:${percent}%"></span></div><div class="project-card-foot"><span><strong>${window.Rafeeq.money(p.confirmedDonations)}</strong><br>${escape(window.Rafeeq.t("raised"))}</span><a href="/project.html?id=${p.projectId}">${escape(window.Rafeeq.t("viewProject"))}</a></div></div></div></article>`;
    }).join("");
    if(!visible.length)grid.innerHTML=`<div class="empty-state">${escape(window.Rafeeq.t("projectUnavailable"))}</div>`;
  };
  try{
    const [categoryRows,projectRows]=await Promise.all([window.Rafeeq.api("/api/categories"),window.Rafeeq.api("/api/projects")]);
    const select=document.getElementById("category-filter");
    categoryRows.forEach(c=>{const option=document.createElement("option");option.value=c.categoryId;option.textContent=c.name;select.append(option);});
    projects=projectRows;render();
  }catch(error){window.Rafeeq.setMessage("catalog-message",error.message);grid.innerHTML="";}
  document.getElementById("project-search").addEventListener("input",render);
  document.getElementById("category-filter").addEventListener("change",render);
  window.addEventListener("rafeeq-language-changed",render);
});
