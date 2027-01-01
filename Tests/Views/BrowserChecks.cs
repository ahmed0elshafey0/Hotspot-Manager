using System.Diagnostics;
using System.IO;

internal static class BrowserChecks
{
    // Exercise the served HTML with synthetic records, without sending any device commands.
    public static async Task Run(string page)
    {
        var browser = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe")
        }.FirstOrDefault(File.Exists);
        if (browser == null)
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
                throw new Exception("No Chromium browser on Windows runner");
            Console.WriteLine("Browser checks skipped (Chrome/Edge not installed)");
            return;
        }
        var folder = Directory.CreateTempSubdirectory("RoutePilot-views-");
        try
        {
            var file = Path.Combine(folder.FullName, "test.html");
            await File.WriteAllTextAsync(file, page.Replace("</html>", """
                <script>
                (async()=>{
                try {
                  const forced=matchMedia('(forced-colors: active)').matches;
                  if(location.hash==='#contrast'&&!forced)throw Error('Forced colors inactive');
                  // The fixture drives state explicitly. An in-flight poll could update the
                  // page after the result marker replaces the body.
                  clearTimeout(pollTimer);
                  schedulePoll=async()=>{};
                  loginView(true);
                  for (const lang of ['en','ar']) for (const theme of ['mint','blue','dark','redwood']) {
                    language.value=lang;language.onchange();
                    if(document.documentElement.dir!==(lang==='en'?'ltr':'rtl'))throw Error('Direction');
                    state={theme,active:true,route:'Wi-Fi → ICS · Ethernet · 192.168.1.201',status:'التوجيه نشط',
                      source:'Source A',target:'Target B',gateway:'192.0.2.1',dnsServers:['192.0.2.53'],sourceState:'Link A',
                      speed:'5 Mbps',lanMbps:12.75,lanTotal:'22 MB',version:'9.8.7',routeToken:'fixture',
                      filters:{adult:false,dns:true,ndpi:false},hourly:Array.from({length:25},(_,i)=>({
                        hourLabel:'T'+String(i).padStart(4,'0'),downloadBytes:i*1048576,uploadBytes:1048576})),
                      monthly:'500 MB',master:true,global:[{domain:'example.org',enabled:true,id:1}],
                      groups:[{name:'Family',members:['02:00:00:00:00:01'],shared:true,spent:true,percent:100,used:'100 MB',limit:'100 MB',renew:'2027-01-01'}],
                      clients:[{name:'هاتف 1',ip:'192.168.1.161',mac:'02:00:00:00:00:01',online:true,
                      quotaPercent:82,monthly:'8 GB',quota:'10 GB',speed:'12 Mbps',down:1,up:1}],
                      policies:[{domain:'timed.test',clients:[],days:127,start:480,end:960,enabled:true},
                        {domain:'device.test',clients:['02:01:02:03:04:05'],days:0,enabled:true}],visits:[],usage:[]};
                    render();
                    if(!['Source A','Target B','192.0.2.1','192.0.2.53','Link A'].every(x=>$('network').textContent.includes(x))||
                      !$('version').textContent.includes('9.8.7')||$('rate').textContent!=='WAN 5 Mbps'||
                      !$('lanRate').textContent.includes('12.75')||$('bars').children.length!==24)throw Error('Overview data');
                    $('bars').firstElementChild.click();
                    if(!$('reading').textContent.startsWith('T0001'))throw Error('Hourly window');
                    const mark=document.createElement('div');siteName(mark,'www.example.test');
                    if(mark.querySelector('.siteMark')?.textContent!=='E')throw Error('Local icon fallback');
                    const dispatch=send,ask=window.confirm,commands=[];
                    try{
                      send=data=>commands.push(data);
                      const clickControls=()=>[$('sharing'),$('master'),...$('filters').children].forEach(b=>b.click());
                      window.confirm=()=>false;clickControls();
                      if(commands.length)throw Error('Cancelled overview command');
                      window.confirm=()=>true;clickControls();
                      if(commands.length!==5||commands[0].action!=='stop'||commands[0].routeToken!=='fixture'||
                        commands[1].action!=='master'||commands[1].enabled!==false||
                        commands.slice(2).some((c,i)=>c.action!=='filter'||c.domain!==Object.keys(state.filters)[i]||
                          c.enabled!==!state.filters[c.domain]))throw Error('Overview command');
                    }finally{send=dispatch;window.confirm=ask}
                    state.active=false;state.waiting=true;render();
                    if(!$('status').classList.contains('starting')||$('sharing').textContent!==tr('Cancel retry','إلغاء المحاولة'))
                      throw Error('Saved route wait state');
                    state.waiting=false;state.starting=true;render();
                    if(!$('sharing').disabled)throw Error('Duplicate start during transition');
                    state.active=true;state.starting=false;render();
                    if($('sharing').disabled||!$('status').classList.contains('live'))throw Error('Active route state');
                    state.observed=false;render();
                    if($('status').textContent!==tr('Check connection','راجع الاتصال')||$('sharing').disabled)
                      throw Error('Unverified sharing must still allow stopping');
                    state.observed=true;render();
                    editPolicy(false,state.groups[0]);
                    const form=$('policyForm'),picker=form.querySelectorAll('select')[1];
                    const removeMember=form.querySelector('table button');
                    state.clients[0].monthly='9 GB';refreshDeviceCards(state);
                    if(!removeMember.isConnected||!form.querySelector('table').textContent.includes('9 GB'))
                      throw Error('Member table replaced during usage refresh');
                    const memberBeforeRefresh=state.clients[0];
                    state.clients=[];refreshDeviceCards(state);refreshDeviceCards(state);
                    if(!removeMember.isConnected||!form.querySelector('table').textContent.includes(memberBeforeRefresh.mac)||
                       !form.querySelector('[type=submit]').disabled)throw Error('Lost group member during refresh');
                    state.clients=[memberBeforeRefresh];refreshDeviceCards(state);
                    if(!removeMember.isConnected||!form.querySelector('table').textContent.includes('9 GB')||
                       form.querySelector('[type=submit]').disabled)throw Error('Group member did not recover');
                    removeMember.click();
                    picker.dispatchEvent(new MouseEvent('mousedown',{button:0,cancelable:true}));
                    const popup=$('devicePopup'),query=popup.querySelector('input');
                    for(const field of [picker,$('device'),$('category'),$('findRecord'),removeMember])
                      if(!field.getAttribute('aria-label'))throw Error('Unnamed control');
                    if(document.activeElement!==query)throw Error('Picker should focus search');
                    query.value='missing';query.oninput();
                    if(popup.querySelector('.stack button')||!popup.querySelector('[role=status]'))throw Error('Member filter');
                    query.value='';query.oninput();
                    query.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true}));
                    if(document.activeElement!==popup.querySelector('.stack button'))throw Error('Result focus');
                    document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowUp',bubbles:true}));
                    if(document.activeElement!==query)throw Error('Return to member search');
                    query.value='1.161';query.oninput();popup.querySelector('.stack button').click();popup.remove();
                    if(picker.options.length!==1||!form.querySelector('table').textContent.includes('192.168.1.161'))throw Error('Member picker');
                    form.hidden=true;
                    if(!$('groupStats').textContent.includes('Family')||!$('devices').textContent.includes('Family'))throw Error('Group summary');
                    if (!$('online').querySelector('.high') || !$('devices').querySelector('.high'))
                      throw Error('Missing progress bars');
                    for (const tab of document.querySelectorAll('nav button')) {
                      tab.click();
                      if(tab.dataset.panel==='routing'){
                        $('mapToggle').click();
                        document.querySelector('.mapList button').click();
                        if(!$('mapInfo').textContent.includes('Family'))throw Error('Device map details');
                        const before=mapZoom;$('mapPlus').click();
                        if(mapZoom<=before)throw Error('Map zoom');
                        $('mapSearch').value='unmatched';drawMap();
                        if(document.querySelector('.mapList button'))throw Error('Map filter');
                        $('mapSearch').value='';drawMap();
                        if(document.documentElement.scrollWidth>innerWidth+1)throw Error('Map overflow '+innerWidth);
                        $('mapToggle').click();
                      }
                      if (tab.dataset.panel==='settings'){
                        showSessionOptions({idleMinutes:10,maxHours:12,allowRemember:true,renew:true,logoutOnIdle:true});
                        if($('idleMinutes').value!=='10'||!$('logoutOnIdle').checked||$('sessionForm').hidden)
                          throw Error('Session form did not load');
                      }
                      if (tab.dataset.panel==='clients') document.querySelector('details').open=true;
                      if (tab.dataset.panel==='sites') {
                        for(const [kind,domain] of [['device','device.test'],['global','example.org'],['schedule','timed.test']]){
                          document.querySelector('[data-kind='+kind+']').click();
                          if($('rules').children.length!==1||$('rules').firstChild.dataset.search!==domain||
                             $('hours').hidden!==(kind!=='schedule')||$('scope').hidden!==(kind==='global'))
                            throw Error('Wrong rule tab '+kind);
                        }
                        $('allDays').click();$('allDays').click();
                        if (!dayBoxes.every(d=>d.checked)) throw Error('Day selection');
                      }
                      if ($(tab.dataset.panel).hidden || document.documentElement.scrollWidth>innerWidth+1)
                        throw Error(theme+' '+tab.dataset.panel+' overflow '+innerWidth+' / '+document.documentElement.scrollWidth);
                    }
                  }
                  const field=document.querySelector('#devices input');
                  field.value='7';field.dispatchEvent(new Event('input',{bubbles:true}));render();
                  if(document.querySelector('#devices input').value!=='7')throw Error('Lost device draft');
                  const device=state.clients[0];
                  Object.assign(device,{quotaPercent:null,overviewPercent:null,monthly:'17.27 MB'});
                  render();
                  const unmeteredFields=$('devices').querySelectorAll('input,select');
                  if(unmeteredFields[3].value!=='Monthly'||unmeteredFields[4].value!=='GB')throw Error('New quota defaults');
                  for(const id of ['online','devices']){
                    const neutral=$(id).querySelector('.quota.unmetered');
                    if(!neutral?.textContent.includes('17.27 MB')||neutral.hasAttribute('aria-valuenow')||
                       getComputedStyle(neutral).minHeight!=='30px')throw Error('Unmetered bar missing '+id);
                  }
                  Object.assign(device,{quotaPercent:null,overviewPercent:66,reviewAccess:true,access:false});
                  render();
                  state.accessLoadFailed=true;render();
                  if(!$('accessWarning'))throw Error('Missing device approval warning');
                  state.accessLoadFailed=false;render();
                  if($('accessWarning'))throw Error('Stale device approval warning');
                  const shared=$('online').querySelector('[role=progressbar]');
                  if($('devices').querySelector('.quota')?.getAttribute('aria-valuenow')!=='66')throw Error('Device group bar');
                  if(shared?.getAttribute('aria-valuenow')!=='66'||!$('online').textContent.includes(tr('Group','مجموعة')))
                    throw Error('Overview group allowance');
                  $('reviewAccess').checked=true;$('reviewAccess').onchange();
                  const accessCard=$('devices').querySelector('article');
                  if(accessCard.hidden)throw Error('Review missed former approval');
                  const statusPicker=$('clientStatus');
                  for(const status of ['on','off','online','offline','spent']){
                    statusPicker.value=status;statusPicker.onchange();
                    if(accessCard.hidden!==['on','offline','spent'].includes(status))throw Error('Device filter '+status);
                  }
                  statusPicker.value='';statusPicker.onchange();
                  const accessButton=accessCard.querySelector('[data-access]');
                  const before=accessButton.textContent;
                  Object.assign(device,{reviewAccess:false,access:true});
                  refreshDeviceCards(state);
                  if(!accessCard.hidden||accessButton.textContent===before||accessCard.querySelector('input').value!=='7')
                    throw Error('Live review, access or draft sync');
                  $('reviewAccess').checked=false;$('reviewAccess').onchange();
                  if(accessCard.hidden)throw Error('Review reset');
                  for(const percent of [0,49,50,79,80,100]){
                    const probe=document.createElement('div');
                    document.body.append(probe);
                    meter(probe,percent);
                    const bar=probe.firstChild,fill=bar.querySelector('span'),caption=bar.querySelector('b');
                    const rect=bar.getBoundingClientRect(),label=caption.getBoundingClientRect();
                    const textStyle=getComputedStyle(caption),fillStyle=getComputedStyle(fill);
                    const invalidColors=forced
                      ? textStyle.backgroundImage!=='none'||textStyle.color==='rgba(0, 0, 0, 0)'||
                        fillStyle.height!=='4px'||fillStyle.backgroundColor===getComputedStyle(bar).backgroundColor
                      : textStyle.backgroundColor!=='rgba(0, 0, 0, 0)'||!textStyle.backgroundImage.includes('gradient')||
                        fillStyle.backgroundColor!==(percent>=80?'rgb(174, 68, 90)':percent>=50?'rgb(172, 85, 13)':'rgb(23, 102, 72)');
                    if(invalidColors||rect.height<28 || Math.abs(rect.top+rect.height/2-label.top-label.height/2)>1 ||
                       Math.abs(rect.left+rect.width/2-label.left-label.width/2)>1 || caption.textContent!==percent+'%' ||
                       Math.abs(fill.getBoundingClientRect().width-rect.width*percent/100)>1)
                      throw Error('Quota bar '+percent);
                    probe.remove();
                  }
                  Object.assign(device,{name:'Renamed',online:false,ip:'192.168.1.50',down:18,up:3,amount:42,period:'Monthly',unit:'GB',deviceToken:'new'});
                  state.policyRevision='rev1';
                  state.groups[0].name='Updated group';
                  state.clients.push({...device,mac:'02:00:00:00:00:02',name:'Added',online:true});
                  refreshDeviceCards(state);
                  const fields=accessCard.querySelectorAll('input,select');
                  if(!accessCard.isConnected||!accessCard.textContent.includes('Renamed')||!accessCard.textContent.includes('Updated group')||
                     fields[0].value!=='7'||fields[2].value!=='42'||fields[3].value!=='Monthly'||fields[4].value!=='GB'||
                     accessCard.querySelector('[data-conflict]').hidden||$('devices').querySelectorAll('article').length!==2)
                    throw Error('Draft, quota or membership sync');
                  const extra={...device,mac:'02:00:00:10:01:20',name:'Unknown',unknown:true,online:true};
                  state.clients.push(extra);refreshOnline(state);refreshDeviceCards(state);
                  const hiddenRow=$('devices').querySelector('[data-unknown=true]');
                  const hiddenLive=$('online').querySelector('[data-unknown=true]');
                  if(!hiddenRow||!hiddenLive||hiddenRow.hidden||hiddenLive.hidden)throw Error('Unknown devices default');
                  $('devices').querySelector('.unknown-toggle').click();
                  refreshDeviceCards(state);refreshOnline(state);
                  if(!hiddenRow.hidden||!hiddenLive.hidden||localStorage.getItem('showUnknownDevices')!=='false')
                    throw Error('Unknown devices collapsed');
                  Object.assign(extra,{unknown:false,name:'Named'});
                  refreshDeviceCards(state);refreshOnline(state);
                  if(hiddenRow.hidden||hiddenLive.hidden)throw Error('Renamed device hidden');
                  extra.unknown=true;refreshDeviceCards(state);
                  $('devices').querySelector('.unknown-toggle').click();
                  if(hiddenRow.hidden||localStorage.getItem('showUnknownDevices')!=='true')throw Error('Unknown devices restored');
                  state.clients.pop();refreshDeviceCards(state);refreshOnline(state);
                  const originalPost=post;
                  post=async()=>({sessions:[],requests:[]});
                  navigate('clients');
                  const details=accessCard.children[1].querySelector('button');
                  details.focus();details.click();
                  if(document.activeElement!==$('detail').querySelector('.backArrow'))throw Error('Detail entry lost focus');
                  $('detail').querySelector('.backArrow').click();
                  if(document.activeElement!==details)throw Error('Device list did not restore focus');
                  details.click();
                  post=originalPost;
                  Object.assign(device,{down:27,ip:'192.168.1.55',monthly:'15 GB',speed:'8 Mbps'});
                  refreshDeviceCards(state);
                  if(!['27','192.168.1.55','15 GB','8 Mbps'].every(v=>$('detail').textContent.includes(v)))throw Error('Detail sync');
                  state.clients.shift();
                  refreshDeviceCards(state);
                  if(!$('detail').hidden||accessCard.isConnected||drafts.has(device.mac)||document.activeElement!==$('clientSearch'))
                    throw Error('Removed device or missing focus fallback');
                  editPolicy(true);
                  const policyEditor=$('policyForm');
                  policyEditor.querySelector('input').value='Local draft';
                  const beforeSwitch=window.confirm;
                  let discardRequests=0;
                  window.confirm=()=>{discardRequests++;return false};
                  editPolicy(true);
                  if(discardRequests||policyEditor.querySelector('input').value!=='Local draft')
                    throw Error('Reopening the active draft lost edits');
                  editPolicy(false);
                  if(discardRequests!==1||policyEditor.querySelector('input').value!=='Local draft')
                    throw Error('Declining a group switch lost profile edits');
                  state.policyRevision='rev2';
                  refreshDeviceCards(state);
                  if(!policyEditor.querySelector('[type=submit]').disabled||policyEditor.firstChild.hidden||
                     policyEditor.querySelector('input').value!=='Local draft')throw Error('Profile conflict');
                  editPolicy(true);
                  if(discardRequests!==2||!policyEditor.querySelector('[type=submit]').disabled)
                    throw Error('Reopening a stale draft silently rebased it');
                  window.confirm=()=>true;
                  editPolicy(false,{id:'pending',name:'Draft',members:[state.clients[0].mac]});
                  window.confirm=()=>false;
                  if(policyEditor.isDirty())throw Error('Fresh group marked dirty');
                  policyEditor.querySelector('table button').click();
                  editPolicy(true);
                  if(!policyEditor.isDirty()||!policyEditor.querySelector('table')||policyEditor.querySelector('table button'))
                    throw Error('Membership-only edit lost during navigation');
                  window.confirm=()=>true;
                  editPolicy(true);
                  if(policyEditor.querySelector('table')||policyEditor.isDirty()||policyEditor.querySelector('[type=submit]').disabled)
                    throw Error('Confirmed discard did not load the fresh profile');
                  window.confirm=beforeSwitch;
                  rows=Array.from({length:1000},(_,i)=>({domain:'host'+i+'.example',outcome:'Observed'}));
                  showRecords();
                  if(document.querySelectorAll('#resultRows article').length!==25)throw Error('Page size');
                  navigate('reports');
                  const controls=$('reportActions');
                  function pager(step){return controls.querySelector('[data-page-step="'+step+'"]')}
                  if(!pager(-1).disabled||pager(1).getAttribute('aria-label')!==tr('Next page','الصفحة التالية'))
                    throw Error('Report pagination labels');
                  pager(1).focus();pager(1).click();
                  if(pageIndex!==1||document.activeElement!==pager(1)||!$('reportPage').textContent.includes('2 / 40'))
                    throw Error('Next page lost keyboard focus');
                  showRecords(38);pager(1).focus();pager(1).click();
                  if(pageIndex!==39||document.activeElement!==pager(-1)||!pager(1).disabled)
                    throw Error('Last report page focus fallback');
                  showRecords(1);pager(-1).focus();pager(-1).click();
                  if(pageIndex!==0||document.activeElement!==pager(1))throw Error('First report page focus fallback');
                  $('findRecord').value='host999';showRecords();
                  if(filtered.length!==1)throw Error('Report search');
                  $('findRecord').value='';
                  for(const theme of ['mint','blue','dark','redwood']){
                    root.dataset.theme=theme;
                    $('resultStatus').value='';$('resultSignal').value='';
                  rows=['Observed','Blocked','Rule match','Filter applied','Allowed','Unknown'].map(outcome=>({outcome,detectionMethod:'DNS'}));
                  showRecords();
                  const outcomes=Array.from(document.querySelectorAll('#resultRows .outcome'));
                  if(outcomes.length!==6||outcomes.some(el=>!el.textContent.trim()))throw Error('Missing status text');
                  if(!forced&&new Set(outcomes.map(el=>getComputedStyle(el).color)).size!==4)throw Error('Status colors');
                  $('resultStatus').value='Blocked';$('resultSignal').value='DNS';showRecords();
                  if(filtered.length!==1||filtered[0].outcome!=='Blocked')throw Error('Status filter');
                  }
                  // Simulate a second operator writing between a dashboard poll and a save.
                  const retryCard=$('devices').querySelector('article'),input=retryCard.querySelector('input');
                  const requests=[],originalFetch=window.fetch;
                  window.fetch=async(url,options)=>{
                    const payload=JSON.parse(options.body);
                    requests.push(payload.action);
                    if(payload.action==='limits')return {status:409,ok:false};
                    if(payload.action!=='state')throw Error('Expected refresh');
                    return {ok:true,status:200,json:async()=>({...state,clients:[{...retryCard.client,down:12,deviceToken:'remote'}]})};
                  };
                  signedIn=true;
                  input.value='17';input.dispatchEvent(new Event('input',{bubbles:true}));
                  await send({action:'limits',mac:retryCard.client.mac,deviceToken:retryCard.client.deviceToken,down:'17',up:'2'});
                  signedIn=false;window.fetch=originalFetch;
                  if(requests.join(',')!=='limits,state'||input.value!=='17'||retryCard.client.deviceToken!=='remote'||
                     retryCard.querySelector('[data-conflict]').hidden||!$('alert').textContent||busy)
                    throw Error('Conflict did not preserve the draft and refresh exactly once');
                  const host={preferences:{icons:false,notifications:false,quota:true,connections:true,updates:false,background:true,desktopLanguage:'ar',desktopTheme:'mint'}};
                  actor.role='Administrator';renderPreferences(host);
                  const panel=$('hostPreferences'),icon=panel.querySelector('[value=icons]');
                  if(panel.hidden||!panel.querySelector('[value=quota]').disabled||icon.disabled)throw Error('Host settings');
                  const oldConfirm=window.confirm;
                  const appearance=panel.querySelectorAll('select');
                  if(appearance.length!==2||appearance[1].options.length!==4||!$('aboutApp').querySelector('p').textContent)throw Error('Appearance and privacy');
                  window.confirm=()=>false;appearance[1].value='blue';await appearance[1].onchange();
                  if(appearance[1].value!=='mint')throw Error('Cancelled appearance edit');
                  window.confirm=()=>false;icon.checked=true;await icon.onchange();window.confirm=oldConfirm;
                  if(icon.checked)throw Error('Consent cancelled');
                  actor.role='Operator';renderPreferences(host);
                  if(!panel.hidden||panel.children.length)throw Error('Host preferences leaked into operator controls');
                  const existing={...state.groups[0],id:'fixture',extraMb:25.5,profileId:'linked'};
                  state.groups=[existing];
                  actor.role='Administrator';
                  editPolicy(false,existing);
                  if(![...policyEditor.querySelectorAll('input')].some(i=>i.value==='25.5')||
                    !policyEditor.querySelector('[data-manage=resetGroup]')||!policyEditor.querySelector('[data-manage=deleteGroup]'))
                    throw Error('Administrator group controls');
                  editPolicy(true,{id:'linked',name:'Linked'});
                  if(policyEditor.querySelector('[data-manage]'))throw Error('Assigned profile deletion');
                  editPolicy(true,{id:'unused',name:'Unused'});
                  if(!policyEditor.querySelector('[data-manage=deleteProfile]'))throw Error('Missing profile deletion');
                  actor.role='Operator';
                  editPolicy(false,existing);
                  if(policyEditor.querySelector('[data-manage]'))throw Error('Operator can delete groups');
                  actor.role='Administrator';
                  const realFetch=window.fetch;
                  let resumes=0;
                  signedIn=true;actor.sessionId='same';
                  window.fetch=async url=>{
                    if(url!=='/resume')throw Error('Reopen counted as activity');
                    resumes++;
                    return {ok:true,json:async()=>({sessionId:'same'})};
                  };
                  await resume();
                  if(resumes!==1||!signedIn)throw Error('Session resume');
                  signedIn=false;window.fetch=realFetch;
                  const account={username:'fixture',role:'Viewer',enabled:true,revision:'first'};
                  setupAccount(account);
                  const originalConfirm=window.confirm;
                  window.confirm=()=>true;
                  $('accountPass').value='temporary';
                  const edits=[];
                  window.fetch=async(url,options)=>{
                    if(url!=='/users')throw Error('Unexpected account request');
                    const edit=JSON.parse(options.body);
                    edits.push(edit);
                    return edit?{status:409,ok:false}:{status:200,ok:true,json:async()=>[{...account,revision:'second',enabled:false}]};
                  };
                  await $('accountForm').onsubmit({preventDefault(){}});
                  window.fetch=originalFetch;window.confirm=originalConfirm;
                  if(edits.length!==2||edits[0].revision!=='first'||edits[1]!==null||$('accountPass').value||
                     !$('alert').textContent)throw Error('Stale account retry');
                  $('userList').querySelector('button').click();
                  if($('accountForm').dataset.revision!=='second'||$('accountEnabled').checked)throw Error('New account revision');
                  actor={role:'Viewer'};deviceTransferPanel();
                  if(!$('deviceTransfer').hidden)throw Error('Viewer transfer');
                  actor={role:'Administrator'};deviceTransferPanel();
                  const transferPanel=$('deviceTransfer'),uploadFile=transferPanel.querySelector('input[type=file]');
                  transferPanel.open=true;
                  const picked=new DataTransfer();
                  picked.items.add(new File(['{}'],'fixture.json',{type:'application/json'}));
                  uploadFile.files=picked.files;
                  const previewUpload=transferPanel.querySelectorAll('button')[1];
                  drafts.clear();
                  closePolicyEditor();
                  for(const full of [false,true]){
                    const kind=transferPanel.querySelector('select');
                    kind.value=full?'profile':'devices';kind.onchange();const selection=new DataTransfer();selection.items.add(new File(['{}'],'mobile.json'));uploadFile.files=selection.files;
                    const calls=[];
                    post=async path=>{calls.push(path);return {ticket:'fixture',day:'2026-12-01',devices:[]}};
                    await previewUpload.onclick();
                    const pendingForm=transferPanel.querySelector('form');
                    if(!pendingForm)throw Error('Missing preview '+full+' '+transferPanel.querySelector('[role=status]').textContent);
                    editPolicy(full);
                    const draftName=$('policyForm').querySelector('input');
                    draftName.value='Unsaved mobile edit';
                    pendingForm.querySelector('[type=password]').value='fixture';
                    pendingForm.querySelector('[type=checkbox]').checked=true;
                    pendingForm.requestSubmit();
                    await previewUpload.onclick();
                    if(calls.join()!==(full?'devices/profile-preview':'devices/preview')||
                       !draftName.isConnected||draftName.value!=='Unsaved mobile edit'||transferPanel.querySelector('form')||
                       !transferPanel.querySelector('[role=status]').textContent)throw Error('Unsafe mobile draft import');
                    closePolicyEditor();
                  }
                  transferPanel.querySelector('select').value='devices';
                  post=async path=>{
                    if(path==='devices/preview')return {ticket:'fixture',day:'2026-12-01',devices:[]};
                    throw Error('Conflict fixture');
                  };
                  await previewUpload.onclick();
                  const restoreForm=transferPanel.querySelector('form');
                  restoreForm.querySelector('[type=password]').value='fixture';
                  restoreForm.querySelector('[type=checkbox]').checked=true;
                  restoreForm.requestSubmit();
                  await Promise.resolve();await Promise.resolve();
                  if(!uploadFile.files.length||transferPanel.querySelector('form')||!transferPanel.textContent.includes('Conflict fixture'))
                    throw Error('Import conflict recovery');
                  await previewUpload.onclick();
                  if(transferPanel.querySelector('[type=password]').value)throw Error('Retry retained password');
                  transferPanel.querySelector('form button[type=button]').click();
                  transferPanel.open=false;post=originalPost;
                  const previewArea=document.createElement('div');document.body.append(previewArea);
                  renderImport(previewArea,{day:'2026-12-01',devices:Array.from({length:21},(_,i)=>({
                    mac:'mac-'+i,name:'<script>test',allowed:true,current:false,matched:false}))},()=>{throw Error('Unexpected import')});
                  if($('deviceTransfer').hidden||previewArea.querySelector('script')||!previewArea.textContent.includes('OFF → OFF')||
                     previewArea.textContent.includes('mac-20'))throw Error('Initial device preview');
                  previewArea.querySelectorAll('button')[1].click();
                  if(!previewArea.contains(document.activeElement)||!previewArea.querySelector('[role=status]').textContent.includes('21'))
                    throw Error('Lost preview focus or page announcement');
                  previewArea.querySelector('input[type=checkbox]').click();
                  if(!previewArea.textContent.includes('mac-20')||!previewArea.textContent.includes('OFF → ON')||
                     previewArea.querySelector('form').checkValidity())throw Error('Device preview pagination or confirmation');
                  const importedChecks=previewArea.querySelectorAll('input[type=checkbox]');
                  importedChecks[1].click();importedChecks[0].click();
                  if(importedChecks[1].checked)throw Error('Changed access retained approval');
                  previewArea.querySelector('form button[type=button]').click();
                  if(previewArea.childElementCount)throw Error('Cancelled preview retained credentials');
                  rows=Array.from({length:10000},(_,i)=>({domain:'match'+i+'.example',outcome:i===1?'Blocked':'Observed'}));
                  $('findRecord').value='MATCH';$('resultStatus').value='';$('resultSignal').value='';showRecords(399);
                  if(pageIndex!==399||reportCells().length!==10001)throw Error('Last report page');
                  const originalClick=HTMLAnchorElement.prototype.click,originalBlob=window.Blob;
                  let csvText,workbookRows;
                  try{
                    HTMLAnchorElement.prototype.click=()=>{};
                    window.Blob=class extends originalBlob{
                      constructor(parts,options){super(parts,options);if(options?.type==='text/csv')csvText=parts.join('')}
                    };
                    post=async (path,body)=>{if(path!=='workbook')throw Error(path);workbookRows=body.rows;return new Blob()};
                    for(const status of ['','Observed']){
                      $('resultStatus').value=status;showRecords(399);
                      $('csv').onclick();await $('xlsx').onclick();
                      const lines=csvText.split('\r\n');
                      if(lines.length!==(status?10000:10001)||lines.length!==workbookRows.length||
                         !workbookRows.slice(1).every(([domain,outcome],i)=>lines[i+1]==='"'+domain+'","'+outcome+'"')||
                         workbookRows.at(-1)[0]!=='match9999.example')throw Error('CSV and Excel windows differ');
                    }
                  }finally{HTMLAnchorElement.prototype.click=originalClick;window.Blob=originalBlob;post=originalPost}
                  rows=[{domain:'first.example',outcome:'Blocked'},{domain:'second.example',outcome:'Observed'}];
                  $('findRecord').value='second.example';$('resultStatus').value='';$('resultSignal').value='';showRecords();
                  if(reportCells().length!==2||reportCells()[1][0]!=='second.example'||$('xlsx').disabled)throw Error('Filtered workbook');
                  rows=[{id:'9007199254740993',eventType:'INTERNET_BLOCKED',details:'أحمد'},{id:21,eventType:'INTERNET_ALLOWED',details:'Test'}];
                  $('findRecord').value='9007199254740993';showRecords();
                  if(filtered.length||!$('csv').disabled)throw Error('Hidden ID matched a report search');
                  $('findRecord').value=tr('internet blocked','إيقاف الإنترنت');showRecords(6);
                  if(pageIndex!==0||filtered.length!==1||reportCells()[1][0]!=='9007199254740993'||$('resultStatus').hidden)throw Error('Localized event search');
                  $('findRecord').value='أحمد';$('resultStatus').value='INTERNET_ALLOWED';showRecords();
                  if(filtered.length)throw Error('Event selector ignored');
                  rows=[{period:'Monthly',level:'80%'},{period:'Monthly',level:'90%'},{period:'Daily',level:'90%'}];
                  $('findRecord').value='';showRecords();
                  $('resultStatus').value='Monthly';$('resultSignal').value='90%';showRecords();
                  if(filtered.length!==1||filtered[0].level!=='90%'||filtered[0].period!=='Monthly')throw Error('Quota selectors');
                  rows=[{result:'CONNECTED'},{result:'ENDED'}];showRecords();
                  $('resultStatus').value='ENDED';showRecords();
                  if(filtered.length!==1||filtered[0].result!=='ENDED')throw Error('Session selector');
                  if(mb('9223372036854775807')!=='8796093022208.00 MiB')throw Error('Exact usage formatting');
                  state.reportToday='2024-03-01';$('reportRange').value='prior';applyRange();
                  if($('from').value!=='2024-02-01'||$('to').value!=='2024-02-29')throw Error('Leap month');
                  state.reportToday='2027-01-01';$('reportRange').value='week';applyRange();
                  if($('from').value!=='2026-12-26'||$('to').value!=='2027-01-01')throw Error('Year boundary');
                  delete state.reportToday;
                  rows=[{domain:'first.example'}];showRecords();
                  syncReportDevices({clients:[{mac:'test',name:'One'}]});$('device').value='test';
                  syncReportDevices({clients:[]});
                  if($('device').value!=='test'||!$('device').selectedOptions[0].disabled||rows.length||!$('csv').disabled)throw Error('Missing device broadened report');
                  $('device').value='';syncReportDevices(state);
                  rows=[{domain:'first.example'}];showRecords();
                  $('category').dispatchEvent(new Event('change'));
                  if(!$('xlsx').disabled||!$('csv').disabled||rows.length)throw Error('Stale report export');
                  // Delay responses so cancellation and late replies are observable without a network.
                  const reportFetch=window.fetch,downloadClick=HTMLAnchorElement.prototype.click;
                  const pendingReports=[];
                  let downloads=0;
                  window.fetch=(url,options)=>new Promise(resolve=>pendingReports.push({url,options,resolve}));
                  HTMLAnchorElement.prototype.click=()=>downloads++;
                  try{
                    $('category').value='requests';
                    $('reportRange').value='';
                    const submit=()=> $('query').onsubmit({preventDefault(){}});
                    const staleReport=submit(),newReport=submit();
                    if(!pendingReports[0].options.signal.aborted||pendingReports[1].options.signal.aborted)
                      throw Error('Replaced report request was not cancelled');
                    pendingReports[0].resolve({ok:false,status:401});
                    await staleReport;
                    pendingReports[1].resolve({ok:true,json:async()=>({requests:[{domain:'fresh.example'}]})});
                    await newReport;
                    if(rows[0]?.domain!=='fresh.example'||$('xlsx').disabled)
                      throw Error('A stale report response replaced the current report');
                    const replacedReport=submit();
                    $('from').dispatchEvent(new Event('change'));
                    if(!pendingReports[2].options.signal.aborted)throw Error('Date change did not cancel the report');
                    pendingReports[2].resolve({ok:true,json:async()=>({requests:[{domain:'old.example'}]})});
                    await replacedReport;
                    if(rows.length||!$('xlsx').disabled)throw Error('Cancelled report recreated results');
                    rows=Array.from({length:26},(_,i)=>({domain:'fresh'+i+'.example'}));
                    showRecords();
                    const firstExport=$('xlsx').onclick();
                    showRecords(1);
                    if(pendingReports[3].options.signal.aborted||!$('xlsx').disabled)
                      throw Error('Changing page interrupted or duplicated a filtered export');
                    $('findRecord').value='fresh2';
                    $('findRecord').oninput();
                    if(!pendingReports[3].options.signal.aborted||$('xlsx').disabled)
                      throw Error('Changing filter did not cancel the workbook');
                    const newExport=$('xlsx').onclick();
                    pendingReports[3].resolve({ok:true,blob:async()=>new Blob()});
                    await firstExport;
                    if(downloads||!$('xlsx').disabled)throw Error('Cancelled workbook interfered with its replacement');
                    pendingReports[4].resolve({ok:true,blob:async()=>new Blob()});
                    await newExport;
                    if(downloads!==1||$('xlsx').disabled)throw Error('Replacement workbook did not download');
                    $('findRecord').value='';
                    clearReport();
                  }finally{window.fetch=reportFetch;HTMLAnchorElement.prototype.click=downloadClick}

                  renderUpdate({token:'limited',current:'1.0',failed:true,retry:'2026-12-31T11:00:00Z',canCheck:false});
                  if(!$('webUpdates').textContent.includes('GitHub')||$('webUpdates').querySelector('button'))throw Error('GitHub cooldown');
                  renderUpdate({token:'check',current:'1.0',active:true,percent:40,speed:'100 KB',remaining:'00:01:05'});
                  if(!$('webUpdates').textContent.includes('100 KB/s')||!$('webUpdates').textContent.includes('00:01:05')||
                     $('webUpdates').querySelectorAll('button').length!==2)throw Error('Web update progress');
                  stopUpdatePoll();
                  if(!$('webUpdates').hidden||$('webUpdates').children.length)throw Error('Update panel left open');
                  actor={role:'Administrator'};
                  const hs={routeToken:'first',hotspot:{name:'fixture',wifi:true,busy:false,limitMb:2048}};
                  {
                    const panel=$('networkReview'), calls=[], savedConfirm=window.confirm;
                    try {
                      post=async (_,body)=>{calls.push(body);return {running:true,opened:true}};
                      async function requestRepair(){
                        panel.querySelector('input').value='test-password';
                        await panel.querySelector('button').onclick();
                      }
                      networkReview(hs);
                      await requestRepair();
                      if(calls.pop()?.action!=='reviewNetwork')throw Error('Unarmed repair');
                      const armed={...hs,hotspot:{...hs.hotspot,allowRepair:true}};
                      networkReview(armed);
                      window.confirm=()=>false;await requestRepair();
                      if(calls.length||panel.querySelector('input').value)throw Error('Cancelled DHCP');
                      window.confirm=()=>true;await requestRepair();
                      const cmd=calls.pop();
                      if(cmd?.action!=='repairDhcp'||!cmd.consent||cmd.routeToken!=='first'||!panel.querySelector('button').disabled)
                        throw Error('Confirmed DHCP');
                      networkReview({...hs,hotspot:{...armed.hotspot,busy:true}});
                      if(!panel.querySelector('button').disabled)throw Error('Busy DHCP');
                      networkReview({...hs,hotspot:{...armed.hotspot,wifi:false}});
                      if(panel.textContent.includes('DHCP'))throw Error('Ethernet DHCP');
                    }finally{window.confirm=savedConfirm;post=originalPost;networkReview(null)}
                  }
                  renderHotspot(hs);
                  const hp=$('hotspotSettings'),amt=hp.querySelector('input[type=number]');
                  if(hp.hidden||amt.value!=='2')throw Error('Wi-Fi editor');
                  amt.value='7';amt.dispatchEvent(new Event('input',{bubbles:true}));
                  renderHotspot(hs);
                  if(!amt.isConnected||amt.value!=='7')throw Error('Lost session draft');
                  renderHotspot({...hs,routeToken:'second'});
                  if(!hp.querySelector('form').inert)throw Error('Stale Wi-Fi form');
                  renderHotspot({...hs,hotspot:{...hs.hotspot,wifi:false}});
                  if(!hp.hidden||hp.children.length)throw Error('Hotspot shown on Ethernet');
                  actor={role:'Viewer'};renderHotspot(hs);
                  if(!hp.hidden||hp.children.length)throw Error('Hotspot shown for viewer');
                  signedIn=true;
                  state.groups=[{id:'g1',name:'Family fixture',members:[]}];
                  state.profiles=[{id:'p1',name:'Profile fixture',down:5,up:2}];
                  state.policyRevision='search';
                  state.visits=[{domain:'recent.example',deviceName:'Phone',timestamp:'2026-12-31',outcome:'Observed',detectionMethod:'DNS'}];
                  state.global=[{id:76,domain:'rule.example',enabled:true}];
                  state.policies=[];state.clients=[{mac:'02:00:00:07:07:07',name:'Search fixture',ip:'192.0.2.134'}];
                  activeKind='global';updateKind();render();
                  for(const [term,key,value] of [['Family fixture','groupId','g1'],['recent.example','domain','recent.example'],['rule.example','ruleId','76']]){
                    openSearch();
                    const match=$('devicePopup').querySelector('input');
                    match.value=term;match.oninput();
                    match.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}));
                    if(document.activeElement.dataset[key]!==value)throw Error('Quick search focus '+term);
                    $('devicePopup')?.remove();
                  }
                  document.dispatchEvent(new KeyboardEvent('keydown',{key:'k',ctrlKey:true}));
                  const lookup=$('devicePopup')?.querySelector('input');
                  if(!lookup||$('devicePopup').textContent.includes('System health'))throw Error('Viewer search');
                  lookup.value='192.0.2.134';lookup.oninput();
                  if(!$('devicePopup').textContent.includes('Search fixture'))throw Error('Device search');
                  $('devicePopup').remove();
                  actor={role:'Administrator'};renderGroups(state,false);
                  openSearch();
                  const speedLookup=$('devicePopup').querySelector('input');
                  speedLookup.value='Profile fixture';speedLookup.oninput();
                  speedLookup.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}));
                  if(document.activeElement.dataset.profileId!=='p1')throw Error('Speed profile search');
                  $('devicePopup')?.remove();
                  openSearch();
                  state.preferences=host.preferences;renderPreferences(state);
                  const settingsLookup=$('devicePopup').querySelector('input');
                  settingsLookup.value='hostPreferences';settingsLookup.oninput();
                  settingsLookup.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}));
                  if(document.activeElement!==$('hostPreferences'))throw Error('Settings shortcut lost keyboard focus');
                  stopUpdatePoll();
                  $('devicePopup')?.remove();actor={role:'Client'};openSearch();
                  if($('devicePopup'))throw Error('Client search permission');
                  actor={role:'Administrator'};signedIn=true;
                  const iconHolder=node($('app'),'div','');
                  siteName(iconHolder,'removed.example');
                  const removedMark=iconHolder.querySelector('.siteMark');
                  queueIcon(removedMark);queueIcon(removedMark);
                  if(iconQueue.get('removed.example')?.size!==1)throw Error('Duplicate icon request');
                  iconHolder.remove();
                  await Promise.resolve();
                  if(iconQueue.has('removed.example'))throw Error('Detached result retained in the icon queue');
                  clearTimeout(iconTimer);iconTimer=0;
                  signedIn=false;clearTimeout(pollTimer);clearTimeout(toastTimer);
                  document.body.textContent='BROWSER_OK';
                } catch (err) { document.body.textContent='BROWSER_ERROR '+err.message; }
                })();
                </script>
                </html>
                """));
            foreach (var (width,contrast) in new[] { (320,false), (360,false), (390,false), (768,false), (1366,false), (1920,false), (390,true) })
            {
                var info = new ProcessStartInfo(browser)
                {
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
                    ArgumentList = { "--headless", "--disable-gpu", "--no-first-run", "--disable-background-networking",
                        "--user-data-dir=" + Path.Combine(folder.FullName,"profile" + width + contrast),
                        "--window-size=" + width + ",800", "--dump-dom", new Uri(file).AbsoluteUri + (contrast ? "#contrast" : "") }
                };
                if (contrast) info.ArgumentList.Insert(1,"--force-high-contrast");
                using var process = Process.Start(info) ?? throw new Exception("Browser did not launch");
                var result = process.StandardOutput.ReadToEndAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                try { await process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { process.Kill(true); throw; }
                var html = await result;
                if (!html.Contains("<body>BROWSER_OK"))
                    throw new Exception("Browser check failed: " + html[Math.Max(0,html.Length-350)..]);
                Console.WriteLine($"Dashboard navigation, themes and meters passed at width {width}, forced colors={contrast}");
            }
        }
        finally
        {
            try { folder.Delete(true); } catch (IOException) { }
        }
    }
}
