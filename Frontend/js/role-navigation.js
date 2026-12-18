(() => {
  const menus = {
    Donor: [
      ['dashboard', '/donor/dashboard.html', 'dashboard'],
      ['explore', '/donor/explore.html', 'search'],
      ['donations', '/donor/dashboard.html?view=donations', 'handCoins'],
      ['groups', '/donor/groups.html', 'users'],
      ['followed', '/donor/dashboard.html?view=followed', 'heart'],
      ['history', '/donor/dashboard.html?view=history', 'history'],
      ['account', '/donor/dashboard.html?view=account', 'user']
    ],
    'Organization Manager': [
      ['dashboard', '/organization/dashboard.html', 'dashboard'],
      ['organization', '/organization/dashboard.html?view=organization', 'building'],
      ['projects', '/organization/dashboard.html?view=projects', 'folder'],
      ['create', '/organization/dashboard.html?view=create', 'plus'],
      ['milestones', '/organization/dashboard.html?view=milestones', 'milestone'],
      ['updates', '/organization/dashboard.html?view=updates', 'update'],
      ['received', '/organization/dashboard.html?view=received', 'handCoins'],
      ['expenses', '/organization/dashboard.html?view=expenses', 'receipt'],
      ['financials', '/organization/dashboard.html?view=financials', 'chart'],
      ['account', '/organization/dashboard.html?view=account', 'user']
    ],
    'Finance Manager': [
      ['dashboard', '/finance/dashboard.html', 'dashboard'],
      ['pending', '/finance/dashboard.html?view=pending', 'clock'],
      ['approved', '/finance/dashboard.html?view=approved', 'check'],
      ['rejected', '/finance/dashboard.html?view=rejected', 'reject'],
      ['reports', '/finance/dashboard.html?view=reports', 'report'],
      ['summaries', '/finance/dashboard.html?view=summaries', 'chartPie'],
      ['account', '/finance/dashboard.html?view=account', 'user']
    ],
    Admin: [
      ['dashboard', '/admin/dashboard.html', 'dashboard'],
      ['orgReviews', '/admin/dashboard.html?view=organization-reviews', 'buildingCheck'],
      ['projectReviews', '/admin/dashboard.html?view=project-reviews', 'clipboard'],
      ['projectManagement', '/admin/dashboard.html?view=project-management', 'folder'],
      ['categories', '/admin/dashboard.html?view=categories', 'tag'],
      ['audit', '/admin/dashboard.html?view=audit', 'audit'],
      ['account', '/admin/dashboard.html?view=account', 'user']
    ]
  };
  const labels = {
    en: {dashboard:'Dashboard',explore:'Explore projects',donations:'My donations',groups:'Group donations',followed:'Followed projects',history:'Donation history',account:'My account',organization:'My organization',projects:'Project management',create:'Create project',milestones:'Project milestones',updates:'Project updates',received:'Donations received',expenses:'Expense requests',financials:'Project financial information',pending:'Pending expense reviews',approved:'Approved expenses',rejected:'Rejected expenses',reports:'Financial reports',summaries:'Project financial summaries',orgReviews:'Organization reviews',projectReviews:'Project reviews',projectManagement:'Project management',categories:'Categories',audit:'System activity / audit records',profile:'Account',signOut:'Sign out',workspace:'Workspace navigation',openMenu:'Open navigation',closeMenu:'Close navigation'},
    ar: {dashboard:'\u0644\u0648\u062d\u0629 \u0627\u0644\u062a\u062d\u0643\u0645',explore:'\u0627\u0633\u062a\u0643\u0634\u0627\u0641 \u0627\u0644\u0645\u0634\u0631\u0648\u0639\u0627\u062a',donations:'\u062a\u0628\u0631\u0639\u0627\u062a\u064a',groups:'\u0627\u0644\u062a\u0628\u0631\u0639\u0627\u062a \u0627\u0644\u062c\u0645\u0627\u0639\u064a\u0629',followed:'\u0627\u0644\u0645\u0634\u0631\u0648\u0639\u0627\u062a \u0627\u0644\u062a\u064a \u0623\u062a\u0627\u0628\u0639\u0647\u0627',history:'\u0633\u062c\u0644 \u0627\u0644\u062a\u0628\u0631\u0639\u0627\u062a',account:'\u062d\u0633\u0627\u0628\u064a',organization:'\u062c\u0645\u0639\u064a\u062a\u064a',projects:'\u0625\u062f\u0627\u0631\u0629 \u0627\u0644\u0645\u0634\u0631\u0648\u0639\u0627\u062a',create:'\u0625\u0646\u0634\u0627\u0621 \u0645\u0634\u0631\u0648\u0639',milestones:'\u0645\u0631\u0627\u062d\u0644 \u0627\u0644\u0645\u0634\u0631\u0648\u0639',updates:'\u062a\u062d\u062f\u064a\u062b\u0627\u062a \u0627\u0644\u0645\u0634\u0631\u0648\u0639',received:'\u0627\u0644\u062a\u0628\u0631\u0639\u0627\u062a \u0627\u0644\u0645\u0633\u062a\u0644\u0645\u0629',expenses:'\u0637\u0644\u0628\u0627\u062a \u0627\u0644\u0645\u0635\u0631\u0648\u0641\u0627\u062a',financials:'\u0645\u0639\u0644\u0648\u0645\u0627\u062a \u0627\u0644\u0645\u0634\u0631\u0648\u0639 \u0627\u0644\u0645\u0627\u0644\u064a\u0629',pending:'\u0645\u0631\u0627\u062c\u0639\u0629 \u0627\u0644\u0645\u0635\u0631\u0648\u0641\u0627\u062a \u0627\u0644\u0645\u0639\u0644\u0642\u0629',approved:'\u0627\u0644\u0645\u0635\u0631\u0648\u0641\u0627\u062a \u0627\u0644\u0645\u0639\u062a\u0645\u062f\u0629',rejected:'\u0627\u0644\u0645\u0635\u0631\u0648\u0641\u0627\u062a \u0627\u0644\u0645\u0631\u0641\u0648\u0636\u0629',reports:'\u0627\u0644\u062a\u0642\u0627\u0631\u064a\u0631 \u0627\u0644\u0645\u0627\u0644\u064a\u0629',summaries:'\u0645\u0644\u062e\u0635\u0627\u062a \u0627\u0644\u0645\u0634\u0631\u0648\u0639\u0627\u062a \u0627\u0644\u0645\u0627\u0644\u064a\u0629',orgReviews:'\u0645\u0631\u0627\u062c\u0639\u0629 \u0627\u0644\u062c\u0645\u0639\u064a\u0627\u062a',projectReviews:'\u0645\u0631\u0627\u062c\u0639\u0629 \u0627\u0644\u0645\u0634\u0631\u0648\u0639\u0627\u062a',projectManagement:'\u0625\u062f\u0627\u0631\u0629 \u0627\u0644\u0645\u0634\u0631\u0648\u0639\u0627\u062a',categories:'\u0627\u0644\u0641\u0626\u0627\u062a',audit:'\u0633\u062c\u0644 \u0627\u0644\u0646\u0634\u0627\u0637 \u0648\u0627\u0644\u062a\u062f\u0642\u064a\u0642',profile:'\u0627\u0644\u062d\u0633\u0627\u0628',signOut:'\u062a\u0633\u062c\u064a\u0644 \u0627\u0644\u062e\u0631\u0648\u062c',workspace:'\u062a\u0646\u0642\u0644 \u0645\u0633\u0627\u062d\u0629 \u0627\u0644\u0639\u0645\u0644',openMenu:'\u0641\u062a\u062d \u0627\u0644\u0642\u0627\u0626\u0645\u0629',closeMenu:'\u0625\u063a\u0644\u0627\u0642 \u0627\u0644\u0642\u0627\u0626\u0645\u0629'}
  };
  const rolePath = {Donor:'/donor/dashboard.html','Organization Manager':'/organization/dashboard.html','Finance Manager':'/finance/dashboard.html',Admin:'/admin/dashboard.html'};
  const viewContent = {
    Donor: {dashboard:['donor-overview','donor-charts','donor-milestones','donated-projects'],donations:['donations'],history:['donation-history'],followed:['followed'],account:['profile']},
    'Organization Manager': {dashboard:['@stats','@charts'],organization:['organization-profile'],projects:['my-projects'],create:['create-project'],milestones:['milestone-editor'],updates:['milestone-editor'],received:['donations-received'],expenses:['expense-requests','expense-history'],financials:['project-financials'],account:['profile']},
    'Finance Manager': {dashboard:['@stats','@charts'],pending:['pending-reviews'],approved:['approved-expenses'],rejected:['rejected-expenses'],reports:['financial-reports'],summaries:['project-summaries'],account:['profile']},
    Admin: {dashboard:['@stats','@charts'], 'organization-reviews':['organization-reviews'],'project-reviews':['project-reviews'],'project-management':['project-management'],categories:['category-management'],audit:['audit-records'],account:['profile']}
  };
  let current;
  function host(){return document.getElementById('dashboard-content')||document.getElementById('donor-dashboard-content');}
  function setTargets(){
    const root=host();if(!root)return;
    const ids=current==='Organization Manager'?['organization-profile','my-projects','create-project','expense-requests','expense-history','project-financials','donations-received']:current==='Admin'?['organization-reviews','project-reviews','project-management','category-management','audit-records']:current==='Finance Manager'?['pending-reviews','approved-expenses','rejected-expenses','financial-reports','project-summaries','expense-review-history']:[];
    Array.from(root.children).filter(node=>node.classList.contains('project-section')).forEach((node,index)=>{if(ids[index])node.id=ids[index];});
    if(!document.getElementById('profile')){
      const section=document.createElement('section');section.id='profile';section.className=current==='Donor'?'dashboard-panel':'project-section';
      const heading=document.createElement('h2');heading.dataset.i18n='profile';heading.textContent=labels[document.documentElement.lang==='ar'?'ar':'en'].profile;
      const summary=document.createElement('p');summary.className='muted';summary.dataset.accountSummary='';section.append(heading,summary);root.append(section);
    }
    const summary=root.querySelector('[data-account-summary]');if(summary&&window.rafeeqUser)summary.textContent=`${window.rafeeqUser.email} · ${current}`;
  }
  function applyPageView(){
    const root=host();if(!root||!current)return 'dashboard';
    const requested=new URLSearchParams(location.search).get('view')||'dashboard';
    const groups=viewContent[current]||{};const view=groups[requested]?requested:'dashboard';const allowed=new Set(groups[view]||groups.dashboard||[]);
    for(const child of Array.from(root.children)){
      const keep=(child.id&&allowed.has(child.id))||(allowed.has('@stats')&&child.classList.contains('stats-grid'))||(allowed.has('@charts')&&child.classList.contains('dashboard-chart-grid'));
      if(!keep)child.remove();
    }
    document.body.dataset.currentView=view;
    return view;
  }
  function render(){
    if(!current||!menus[current])return;
    setTargets();const view=applyPageView();const ar=document.documentElement.lang==='ar',dict=labels[ar?'ar':'en'];
    const viewKey=view==='organization-reviews'?'orgReviews':view==='project-reviews'?'projectReviews':view==='project-management'?'projectManagement':view==='categories'?'categories':view;
    const title=document.getElementById('role-title');if(title)title.textContent=`${dict[viewKey]||dict.dashboard} · ${window.rafeeqUser?.fullName||''}`;
    document.title=`${dict[viewKey]||dict.dashboard} · Rafeeq`;
    let sidebar=document.getElementById('role-sidebar');
    if(!sidebar){sidebar=document.createElement('aside');sidebar.id='role-sidebar';sidebar.className='role-sidebar';document.body.append(sidebar);document.body.classList.add('has-role-sidebar');}
    sidebar.setAttribute('aria-label',dict.workspace);
    const escapeHtml=value=>String(value||'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
    const logout=document.getElementById('logout-button');logout?.remove();
    const visibleMenu=current==='Organization Manager'&&!window.rafeeqHasOrganization?menus[current].filter(([key])=>['dashboard','organization','account'].includes(key)):menus[current];
    const activeView=new URLSearchParams(location.search).get("view")||"dashboard";const activeIndex=visibleMenu.findIndex(([,href])=>{const link=new URL(href,location.href);return link.pathname===location.pathname&&(link.searchParams.get("view")||"dashboard")===activeView;});
    sidebar.innerHTML=`<a class="role-sidebar-brand" href="${rolePath[current]}"><span class="brand-word">${ar?'\u0631\u0641\u064a\u0642':'Rafeeq'}</span></a><div class="role-account"><span class="role-avatar">${escapeHtml((window.rafeeqUser?.fullName||'R').trim().charAt(0).toLocaleUpperCase())}</span><span><strong>${escapeHtml(window.rafeeqUser?.fullName)}</strong><small>${escapeHtml(current)}</small></span></div><nav>${visibleMenu.map(([key,href,icon],index)=>{const active=index===activeIndex;return `<a class="role-nav-link ${active?'active':''}" href="${href}" ${active?'aria-current="page"':''}>${window.RafeeqIcons.svg(icon)}<span>${dict[key]}</span></a>`}).join('')}</nav><div class="role-sidebar-footer"></div>`;
    if(logout){logout.classList.add('role-sidebar-logout');logout.textContent=dict.signOut;sidebar.querySelector('.role-sidebar-footer').append(logout);}
    let toggle=document.getElementById('role-sidebar-toggle');if(!toggle){toggle=document.createElement('button');toggle.id='role-sidebar-toggle';toggle.type='button';toggle.className='role-sidebar-toggle';toggle.setAttribute('aria-expanded','false');toggle.innerHTML=window.RafeeqIcons.svg('menu');document.querySelector('.site-header')?.prepend(toggle);toggle.addEventListener('click',()=>{const open=document.body.classList.toggle('role-sidebar-open');toggle.setAttribute('aria-expanded',String(open));});}
    toggle.setAttribute('aria-label',dict.openMenu);
    let backdrop=document.getElementById('role-sidebar-backdrop');if(!backdrop){backdrop=document.createElement('button');backdrop.id='role-sidebar-backdrop';backdrop.className='role-sidebar-backdrop';backdrop.type='button';document.body.append(backdrop);backdrop.addEventListener('click',()=>{document.body.classList.remove('role-sidebar-open');toggle.setAttribute('aria-expanded','false');});}
    backdrop.setAttribute('aria-label',dict.closeMenu);
  }
  document.addEventListener('DOMContentLoaded',async()=>{try{window.rafeeqUser=await window.Rafeeq.api('/api/auth/me');current=window.rafeeqUser.role;if(!menus[current])return;document.body.dataset.userRole=current;render();}catch{return;}});
  window.addEventListener('rafeeq-language-changed',render);
  window.addEventListener('rafeeq-dashboard-rendered',render);
})();
