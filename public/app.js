'use strict';
const $ = s => document.querySelector(s);
const icons={
  send:'<path d="m21 3-7 18-4-7-7-4 18-7Z"/><path d="m10 14 5-5"/>',
  history:'<path d="M3 10a9 9 0 1 1 2 8M3 4v6h6"/><path d="M12 7v5l3 2"/>',
  settings:'<path d="m9 3-.6 2.1-2 .9-2-.5L2.9 8l1.5 1.6-.1 2.3L3 13.5l1.5 2.6 2.2-.4 1.9 1.1.4 2.2h3l.5-2.1 2-1 2 .6 1.5-2.6-1.5-1.7.1-2.2L19 8.4l-1.5-2.6-2.2.4-1.9-1.1L13 3Z" transform="translate(1 1)"/><circle cx="12" cy="12" r="3"/>',
  wifi:'<path d="M3 8a15 15 0 0 1 18 0M6 12a10 10 0 0 1 12 0m-9 4a5 5 0 0 1 6 0"/><circle cx="12" cy="20" r=".5"/>',
  files:'<path d="M14 3H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9Z"/><path d="M14 3v6h6M8 13h8m-8 4h5"/>',
  plus:'<path d="M12 5v14M5 12h14"/>',
  link:'<path d="m10 13 4-4m-6 6-1 1a4 4 0 0 1-6-6l4-4a4 4 0 0 1 6 0m2 3 1-1a4 4 0 0 1 6 6l-4 4a4 4 0 0 1-6 0" transform="translate(1 1)"/>',
  windows:'<rect x="3" y="4" width="18" height="13" rx="2"/><path d="M8 21h8m-4-4v4"/>',
  android:'<rect x="6" y="2" width="12" height="20" rx="3"/><path d="M10 5h4m-3 14h2"/>',
  receive:'<path d="M12 3v12m-5-5 5 5 5-5M4 16v4a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-4"/>',
  arrow:'<path d="M4 12h16m-6-6 6 6-6 6"/>'
};
function icon(name){return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[name]||icons.files}</svg>`;}
document.querySelectorAll('[data-icon]').forEach(el=>el.innerHTML=icon(el.dataset.icon));
const escapeHTML = v => String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const key=new URLSearchParams(location.hash.slice(1)).get('key')||'';
let state=null, tab='send', lastRender='', incomingId='', dialogMode='', busy=false;
const samples=new Map();
async function api(route,data){const r=await fetch('/api/'+route,{method:data===undefined?'GET':'POST',headers:{'X-NearDrop-Key':key,'Content-Type':'application/json'},body:data===undefined?undefined:JSON.stringify(data)});const value=await r.json();if(!r.ok)throw new Error(value.error||'Không thực hiện được');return value;}
function toast(message){$('#toast').textContent=message;$('#toast').hidden=false;clearTimeout(toast.timer);toast.timer=setTimeout(()=>$('#toast').hidden=true,4500);}
function bytes(n){if(n<1024)return n+' B';const units=['KB','MB','GB','TB'];let i=-1;do{n/=1024;i++;}while(n>=1024&&i<3);return n.toLocaleString('vi-VN',{maximumFractionDigits:n<10?1:0})+' '+units[i];}
const active=t=>['waiting','sending','receiving','verifying'].includes(t.status);
const statuses={waiting:'Chờ xác nhận',sending:'Đang gửi',receiving:'Đang nhận',verifying:'Đang kiểm tra',completed:'Hoàn tất',failed:'Thất bại',rejected:'Đã từ chối',cancelled:'Đã hủy',expired:'Hết thời gian'};
function showTab(name){tab=name;if(state)render();document.querySelectorAll('.view').forEach(v=>v.hidden=v.id!==name+'View');document.querySelectorAll('[data-tab]').forEach(b=>b.classList.toggle('active',b.dataset.tab===name));}
document.querySelectorAll('[data-tab]').forEach(b=>b.onclick=()=>showTab(b.dataset.tab));
$('#showActivity').onclick=()=>showTab('activity');
let refreshTimer=null,refreshing=false;
window.shendResume=()=>{clearTimeout(refreshTimer);refreshTimer=setTimeout(refresh,0);};
document.addEventListener('visibilitychange',()=>{if(!document.hidden)window.shendResume();});
async function refresh(){if(refreshing)return;refreshing=true;try{state=await api('state');const serialized=JSON.stringify(state,(name,value)=>name==='seen'?undefined:value);if(serialized!==lastRender){lastRender=serialized;render();}$('#notice').hidden=!state.notice;$('#notice').textContent=state.notice||'';}catch(e){$('#notice').textContent=key?'Mất kết nối ứng dụng. Hãy đóng và mở lại Shend.':'Hãy mở Shend từ ứng dụng trên máy để gửi và nhận file.';$('#notice').hidden=false;}finally{refreshing=false;clearTimeout(refreshTimer);refreshTimer=setTimeout(refresh,document.hidden?10000:state?.transfers.some(active)?800:3000);}}
function transferHTML(t){
  const s=samples.get(t.id)||{bytes:t.transferred,time:Date.now(),speed:0};const now=Date.now();if(now-s.time>800){s.speed=Math.max(0,(t.transferred-s.bytes)/(now-s.time)*1000);s.bytes=t.transferred;s.time=now;}samples.set(t.id,s);
  const progress=t.total?Math.min(100,t.transferred/t.total*100):(t.status==='completed'?100:0);
  const details=t.files.length===1?t.files[0].name:`${t.files.length} file`;
  return `<article class="transfer ${escapeHTML(t.status)}"><div class="transfer-top"><span class="transfer-symbol">${icon(t.direction==='out'?'send':'receive')}</span><div class="transfer-info"><strong>${t.direction==='out'?'Gửi đến':'Nhận từ'} ${escapeHTML(t.deviceName)}</strong><small>${escapeHTML(details)} · ${bytes(t.total)}</small></div><span class="transfer-status">${statuses[t.status]||escapeHTML(t.status)}</span>${active(t)?`<button class="icon-button" data-cancel="${escapeHTML(t.id)}" aria-label="Hủy truyền">×</button>`:''}</div>${active(t)&&t.status!=='waiting'?`<div class="progress" role="progressbar" aria-valuenow="${Math.round(progress)}" aria-valuemin="0" aria-valuemax="100" aria-label="Tiến trình truyền"><i style="width:${progress}%"></i></div><div class="progress-meta"><span>${bytes(t.transferred)} / ${bytes(t.total)}</span><span>${['sending','receiving'].includes(t.status)?bytes(s.speed)+'/s · ':''}${Math.floor(progress)}%</span></div>`:''}${t.direction==='in'&&t.status==='completed'?`<div class="incoming-actions"><button class="text-button" data-open-history="${escapeHTML(t.id)}">Mở file</button><button class="text-button" data-history-folder="${escapeHTML(t.id)}">Thư mục chứa</button></div>`:''}${t.message?`<p class="transfer-message">${escapeHTML(t.message)}</p>`:''}</article>`;
}
function updateHTML(el,html){if(el._shendHTML===html)return;el._shendHTML=html;el.innerHTML=html;}
function render(){
  let favoritesPanel=$('#favoritesPanel');if(!favoritesPanel){favoritesPanel=document.createElement('div');favoritesPanel.id='favoritesPanel';favoritesPanel.className='setting';$('#settingsView .settings-list').prepend(favoritesPanel);}
  updateHTML(favoritesPanel,`<div><h2>Thiết bị yêu thích · Tự nhận file</h2><p>Mã của thiết bị này: ${escapeHTML((state.self.pairingCode||"Đang tải").match(/.{1,4}/g)?.join("-")||"")}. Nhập mã này ở máy nhận để tin cậy thiết bị này. Thiết bị khác vẫn cần bạn đồng ý.</p>${(state.favorites||[]).length?(state.favorites||[]).map(f=>`<div class="favorite-row"><strong>${escapeHTML(f.name)}</strong><button class="text-button" data-unfavorite="${escapeHTML(f.id)}">Bỏ yêu thích</button></div>`).join(''):'<p>Chưa có thiết bị yêu thích.</p>'}</div>`);
  const self=state.self;$('#selfName').textContent=self.name;$('#settingsName').textContent=self.name;$('#selfIcon').innerHTML=icon(self.platform);$('#downloadDir').textContent=self.downloadDir;
  updateHTML($('#addresses'),self.addresses.length?self.addresses.map(ip=>`<span class="address">${escapeHTML(ip)}:${self.port}</span>`).join(''):'<span class="small-label">Chưa có kết nối mạng Wi-Fi hoặc LAN.</span>');
  $('#peerCount').textContent=state.peers.length;$('#emptyDevices').hidden=state.peers.length>0;
  const sending=state.transfers.some(t=>t.direction==='out'&&active(t));
  updateHTML($('#devices'),state.peers.map(p=>`<button class="device" data-peer="${escapeHTML(p.id)}" ${sending?'disabled':''}><span class="device-dot"></span><span class="device-illustration">${icon(p.platform)}</span><strong>${escapeHTML(p.name)}</strong><span class="device-sub">${p.platform==='android'?'Android':'Windows'} · ${escapeHTML(p.host)}</span><span class="device-action">${state.selected.length?'Gửi '+state.selected.length+' file':'Chọn file để gửi'} ${icon('arrow')}</span></button>`).join(''));
  const total=state.selected.reduce((s,f)=>s+f.size,0);$('#fileSummary').textContent=state.selected.length?`${state.selected.length} file đã chọn · ${bytes(total)}`:'';
  $('#emptyFiles').hidden=state.selected.length>0;$('#clear').hidden=!state.selected.length;
  updateHTML($('#files'),state.selected.map(f=>`<div class="file-row"><span class="file-kind">${escapeHTML((f.name.includes('.')?f.name.split('.').pop():'FILE').slice(0,5).toUpperCase())}</span><div class="file-info"><strong title="${escapeHTML(f.name)}">${escapeHTML(f.name)}</strong><small>${bytes(f.size)}</small></div><button class="icon-button" data-remove="${escapeHTML(f.id)}" aria-label="Bỏ chọn ${escapeHTML(f.name)}">×</button></div>`).join(''));
  const live=state.transfers.filter(active);$('#liveHeading').hidden=!live.length;updateHTML($('#liveTransfers'),live.map(transferHTML).join(''));updateHTML($('#history'),state.transfers.map(transferHTML).join(''));$('#emptyHistory').hidden=state.transfers.length>0;$('#activityCount').hidden=!live.length;$('#activityCount').textContent=live.length;
  const incoming=state.transfers.find(t=>t.direction==='in'&&t.status==='waiting');
  if(incoming){if(incomingId!==incoming.id){incomingId=incoming.id;const el=$('#incoming');el.innerHTML=`<div class="incoming-symbol">${icon('receive')}</div><h2>${escapeHTML(incoming.deviceName)} muốn gửi file</h2><p>${incoming.files.length} file · ${bytes(incoming.total)}</p><div class="incoming-files">${incoming.files.slice(0,8).map(f=>escapeHTML(f.name)).join('<br>')}${incoming.files.length>8?'<br>Và '+(incoming.files.length-8)+' file khác':''}</div><p class="incoming-note">Chỉ chấp nhận nếu bạn nhận ra thiết bị gửi.</p><div class="incoming-actions"><button class="secondary-button" data-reject="${escapeHTML(incoming.id)}">Từ chối</button><button class="primary-button" data-accept="${escapeHTML(incoming.id)}">Nhận file</button></div>`;if(incoming.canFavorite){const label=document.createElement("label");label.className="favorite-choice";label.innerHTML="<input id=trustSender type=checkbox> Thêm vào yêu thích, tự nhận lần sau";const code=document.createElement("input");code.id="pairingCode";code.className="pairing-input";code.placeholder="Mã trong Cài đặt trên thiết bị gửi";code.maxLength=14;code.autocomplete="off";code.hidden=true;label.querySelector("input").onchange=e=>{code.hidden=!e.target.checked;};el.querySelector(".incoming-actions").before(code);el.querySelector(".incoming-actions").before(label);}el.hidden=false;}}else{$('#incoming').hidden=true;incomingId='';}
}
function native(command){if(window.Native&&typeof window.Native[command]==='function')window.Native[command]();else if(window.chrome?.webview)window.chrome.webview.postMessage(command);else toast('Chức năng này cần mở từ ứng dụng Shend.');}
$('#pick').onclick=()=>native('pickFiles');$('#openFolder').onclick=()=>native('openFolder');
$('#clear').onclick=()=>api('clear',{}).catch(e=>toast(e.message));
document.addEventListener('click',async e=>{
  const b=e.target.closest('button');if(!b||busy)return;
  try{
    if(b.dataset.peer){if(!state.selected.length){native('pickFiles');toast('Chọn file xong, bấm lại thiết bị để gửi.');return;}const target=state.peers.find(p=>p.id===b.dataset.peer);if(!target)return;if(target.trusted){busy=true;await api('send',{peerId:target.id});toast('Đã gửi yêu cầu');return;}window.pendingPeer=target.id;showDialog('send');$('#dialogTitle').textContent='Xác minh thiết bị nhận';$('#dialogDescription').textContent='Lần đầu nhập mã trong Cài đặt trên '+target.name+'. Mã chỉ cần nhập một lần cho thiết bị này.';$('#dialogLabel').textContent='Mã đối chiếu thiết bị nhận';$('#dialogInput').value='';$('#dialogInput').required=false;$('#dialogInput').placeholder='Mã gồm 12 ký tự';$('#dialogSubmit').textContent='Gửi file';return;}
    if(b.dataset.remove)await api('remove',{id:b.dataset.remove});
    if(b.dataset.cancel)await api('cancel',{id:b.dataset.cancel});
    if(b.dataset.accept){busy=true;await api('accept',{id:b.dataset.accept,favorite:!!document.querySelector('#trustSender')?.checked,pairingCode:document.querySelector('#pairingCode')?.value||''});}
    if(b.dataset.reject)await api('reject',{id:b.dataset.reject});
    if(b.dataset.unfavorite)await api('unfavorite',{id:b.dataset.unfavorite});
  }catch(err){toast(err.message);}finally{busy=false;}
});
function showDialog(mode){$('#dialogInput').required=true;dialogMode=mode;$('#dialogTitle').textContent=mode==='connect'?'Kết nối bằng IP':'Tên thiết bị của bạn';$('#dialogDescription').textContent=mode==='connect'?'Mở Cài đặt trên thiết bị kia để xem địa chỉ kết nối.':'Tên này hiển thị trên các thiết bị cùng mạng.';$('#dialogLabel').textContent=mode==='connect'?'Địa chỉ thiết bị':'Tên thiết bị';$('#dialogInput').value=mode==='connect'?'':state?.self.name||'';$('#dialogInput').placeholder=mode==='connect'?'192.168.1.5:45878':'Ví dụ: Laptop của An';$('#dialogInput').maxLength=mode==='connect'?40:60;$('#dialogError').textContent='';$('#dialogSubmit').textContent=mode==='connect'?'Kết nối':'Lưu tên';$('#inputDialog').showModal();$('#dialogInput').focus();}
$('#connect').onclick=()=>showDialog('connect');$('#rename').onclick=()=>showDialog('rename');$('#settingsRename').onclick=()=>showDialog('rename');$('#dialogClose').onclick=()=>$('#inputDialog').close();
$('#inputForm').onsubmit=async e=>{e.preventDefault();$('#dialogSubmit').disabled=true;try{const value=$('#dialogInput').value.trim();if(dialogMode==='send'){await api('send',{peerId:window.pendingPeer,recipientCode:value});$('#inputDialog').close();toast('Đang chờ thiết bị nhận');return;}if(!value)throw new Error('Hãy nhập thông tin');await api(dialogMode==='connect'?'connect':'settings',dialogMode==='connect'?{address:value}:{name:value});$('#inputDialog').close();toast(dialogMode==='connect'?'Đã tìm thấy thiết bị':'Đã đổi tên thiết bị');}catch(err){$('#dialogError').textContent=err.message;}finally{$('#dialogSubmit').disabled=false;}};
window.nearDropError=toast;
refresh();
