/* NearDrop local protocol v1. No external services or runtime dependencies. */
const http = require('node:http');
const https=require('node:https');
const {certificate,agentOptions}=require('./tls.cjs');
const {dpapi}=require('./key-store.cjs');
const dgram = require('node:dgram');
const os = require('node:os');
const fs = require('node:fs');
const fsp = fs.promises;
const path = require('node:path');
const crypto = require('node:crypto');
const { Transform } = require('node:stream');
const { pipeline } = require('node:stream/promises');
const GROUP = '239.255.77.77', DISCOVERY_PORT = 45877;
const token = () => crypto.randomBytes(24).toString('hex');
const pairingCode = key => crypto.createHash('sha256').update(Buffer.from(key,'base64')).digest('hex').slice(0,12).toUpperCase();
const offerMessage = b => [b.device.id,b.device.name,b.recipientKey,String(b.timestamp),b.id,b.secret,...b.files.map(f=>`${f.id}:${f.size}:${Buffer.from(f.name).toString('base64')}`)].join('\n');
const cleanName = name => path.basename(String(name).replace(/\\/g, '/')).replace(/[<>:"/\\|?*\x00-\x1f]/g, '_').replace(/[. ]+$/g, '').slice(0, 180) || 'file';
function publicError(error){
  if(error&&typeof error.code==='string')return 'Không xử lý được yêu cầu. Kiểm tra kết nối và nơi lưu trên thiết bị nhận.';
  return error&&error.message?error.message:'Không xử lý được yêu cầu';
}
function localIP(ip) {
  return /^(127\.|10\.|192\.168\.|169\.254\.|172\.(1[6-9]|2\d|3[01])\.)/.test(ip || '');
}
function validFiles(files) {
  return Array.isArray(files) && files.length > 0 && files.length <= 1000 && files.every(f =>
    typeof f.id === 'string' && /^[a-zA-Z0-9_-]{1,80}$/.test(f.id) && typeof f.name === 'string' && f.name.length > 0 &&
    Number.isSafeInteger(f.size) && f.size >= 0) && new Set(files.map(f => f.id)).size === files.length &&
    Number.isSafeInteger(files.reduce((n, f) => n + f.size, 0));
}
function addresses() {
  return Object.values(os.networkInterfaces()).flat().filter(n => n.family === 'IPv4' && !n.internal && localIP(n.address)).map(n => n.address);
}
function json(res, status, value) {
  if (res.destroyed) return;
  res.writeHead(status, {'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff'});
  res.end(JSON.stringify(value));
}
async function readJSON(req) {
  const pieces = []; let size = 0;
  for await (const p of req) { size += p.length; if (size > 1024 * 1024) throw new Error('Yêu cầu quá lớn'); pieces.push(p); }
  return JSON.parse(Buffer.concat(pieces).toString('utf8') || '{}');
}
class NearDrop {
  constructor(options = {}) {
    this.options = options;
    this.root = options.dataDir || path.join(process.env.LOCALAPPDATA || os.homedir(), 'NearDrop');
    fs.mkdirSync(this.root, {recursive:true});
    this.settingsFile = path.join(this.root, 'settings.json');
    let saved={};if(fs.existsSync(this.settingsFile))saved=JSON.parse(fs.readFileSync(this.settingsFile));if(saved.protectedKey)saved.privateKey=dpapi(saved.protectedKey,true);
    this.id = saved.id || token(); this.name = saved.name || os.hostname();
    this.favorites=saved.favorites||{};this.recipients=saved.recipients||{};this.rates=new Map();this.connections=new Map();this.replays=saved.replays||{};
    if(saved.privateKey&&saved.publicKey){this.privateKey=saved.privateKey;this.publicKey=saved.publicKey;}else{
      const pair=crypto.generateKeyPairSync('rsa',{modulusLength:2048});
      this.privateKey=pair.privateKey.export({type:'pkcs8',format:'der'}).toString('base64');this.publicKey=pair.publicKey.export({type:'spki',format:'der'}).toString('base64');
    }
    this.downloadDir = options.downloadDir || saved.downloadDir || path.join(os.homedir(), 'Downloads', 'NearDrop');
    this.protectedKey=process.platform==='win32'?(saved.protectedKey||dpapi(this.privateKey)):null;this.key = token(); this.peers = new Map(); this.selected = []; this.transfers = new Map();
    this.display=saved.display||{};this.listenPort=saved.listenPort||45878;this.port = options.port ?? this.listenPort; this.platform = 'windows'; this.notice = '';require('./features.cjs')(this);require('./chat.cjs')(this);this.saveSettings();
  }
  saveSettings() { fs.writeFileSync(this.settingsFile+'.tmp', JSON.stringify({id:this.id, name:this.name, downloadDir:this.downloadDir,privateKey:this.protectedKey?undefined:this.privateKey,protectedKey:this.protectedKey,publicKey:this.publicKey,favorites:this.favorites,recipients:this.recipients,replays:this.replays,listenPort:this.listenPort,display:this.display}));fs.renameSync(this.settingsFile+'.tmp',this.settingsFile); }
  info() { return {app:'neardrop', version:1, id:this.id, name:this.name, platform:this.platform, port:this.port,protocol:'https',publicKey:this.publicKey}; }
  state(compact = false) {
    this.persistHistory();const now = Date.now();
    return {chats:this.chats.map(({publicKey,...message})=>message),favorites:Object.entries(this.favorites).map(([id,f])=>({id,name:f.name})),self:{...this.info(),display:this.display, pairingCode:pairingCode(this.publicKey),addresses:addresses(), downloadDir:this.downloadDir}, selected:this.selected.map(({id,name,size})=>({id,name,size})),
      peers:[...this.peers.values()].filter(p=>now-p.seen<18000).map(p=>({...p,trusted:((this.favorites[p.id]?.paired&&this.favorites[p.id]?.publicKey===p.publicKey)||this.recipients[p.id]?.publicKey===p.publicKey)})),
      transfers:[...this.transfers.values()].slice(-60).reverse().map(t=>({id:t.id,direction:t.direction,deviceName:t.deviceName,canFavorite:!!t.verifiedKey,files:t.files.map(({id,name,size})=>({id,name,size})),total:t.total,transferred:t.transferred,status:t.status,message:t.message||'',createdAt:t.createdAt})).concat(compact ? [] : this.archive.filter(x=>!this.transfers.has(x.id)).map(({outputs,...entry})=>entry)), notice:this.notice};
  }
  async start() {
    this.uiServer=http.createServer((req,res)=>this.route(req,res).catch(e=>json(res,400,{error:e.message})));
    await new Promise(r=>this.uiServer.listen(0,'127.0.0.1',r));this.uiPort=this.uiServer.address().port;
    this.server = https.createServer(certificate(this.privateKey),(req,res)=>this.route(req,res).catch(e=>{ if (!res.headersSent) json(res,400,{error:publicError(e)}); else res.destroy(); }));
    this.server.maxConnections=32;this.server.setTimeout(30000);this.server.maxRequestsPerSocket=100;this.server.on('connection',socket=>{const ip=socket.remoteAddress;const n=(this.connections.get(ip)||0)+1;if(n>8){socket.destroy();return;}this.connections.set(ip,n);socket.on('close',()=>{const left=(this.connections.get(ip)||1)-1;if(left<=0)this.connections.delete(ip);else this.connections.set(ip,left);});});this.server.requestTimeout = 3600000; this.server.headersTimeout = 15000;
    for (let n=0;;n++) {
      try { await new Promise((resolve,reject)=>{ const error=e=>reject(e); this.server.once('error',error); this.server.listen(this.port,'0.0.0.0',()=>{this.server.removeListener('error',error);resolve();}); }); break; }
      catch(e) { if(e.code!=='EADDRINUSE'||n>=20)throw e; this.port++; }
    }
    this.port = this.server.address().port;
    if(this.options.discovery!==false) this.startDiscovery();
    this.expiry = setInterval(()=>{for(const [id,t]of this.transfers){if(t.direction==='in'&&t.status==='receiving'&&Date.now()-(t.touched||t.acceptedAt)>120000){t.request?.destroy();this.fail(t,new Error('Phiên nhận không hoạt động đã hết hạn'));}if(!['waiting','sending','receiving','verifying'].includes(t.status)&&this.transfers.size>100)this.transfers.delete(id);}for(const t of this.transfers.values())if(t.direction==='in'&&t.status==='waiting'&&Date.now()-t.createdAt>90000){t.status='expired';t.message='Yêu cầu đã hết hạn';}},3000);
    return this;
  }
  startDiscovery() {
    this.udp=dgram.createSocket({type:'udp4',reuseAddr:true});
    this.udp.on('error',e=>{this.notice='Tìm tự động chưa hoạt động. Hãy kết nối bằng địa chỉ IP.';});
    this.udp.on('message',(data,from)=>{try{
      if(data.length>8192||!localIP(from.address))return;
      const p=JSON.parse(data); if(p.app!=='neardrop'||p.version!==1||p.id===this.id||!p.id||!Number.isInteger(p.port)||p.port<1||p.port>65535)return;
      const fresh=!this.peers.has(p.id); this.peers.set(p.id,{id:String(p.id).slice(0,80),name:String(p.name||'Thiết bị').slice(0,80),publicKey:p.publicKey,platform:p.platform==='android'?'android':'windows',host:from.address,port:p.port,seen:Date.now()});
      if(this.peers.size>256)this.peers.delete(this.peers.keys().next().value);if(fresh)this.announce();if(this.favorites[p.id])this.refreshFavorite(p.id);
    }catch{}});
    this.udp.bind(DISCOVERY_PORT,()=>{
      this.udp.setBroadcast(true); this.udp.setMulticastTTL(1); this.udp.setMulticastLoopback(true);
      for(const ip of addresses()) {try{this.udp.addMembership(GROUP,ip);}catch{}}
      this.announce(); this.discoveryTimer=setInterval(()=>{this.announce();this.refreshKnownPeers();},4000);
    });
  }
  async refreshFavorite(id){const p=this.peers.get(id),f=this.favorites[id];if(!p||!f||Date.now()-(f.checked||0)<10000)return;f.checked=Date.now();try{const info=await this.request(p.host,p.port,'GET','/v1/info',undefined,f.publicKey);if(info.id===id&&info.publicKey===f.publicKey&&info.name!==f.name){f.name=String(info.name).slice(0,80);this.saveSettings();}}catch{}}
  async refreshKnownPeers(){
    if(this.probingPeers)return;
    this.probingPeers=true;
    try{
      const now=Date.now();
      const stale=[...this.peers.values()].filter(p=>p.publicKey&&now-p.seen>10000&&now-p.seen<300000).slice(0,4);
      await Promise.allSettled(stale.map(async peer=>{
        const info=await this.request(peer.host,peer.port,'GET','/v1/info',undefined,peer.publicKey);
        if(info.id!==peer.id||info.publicKey!==peer.publicKey||info.app!=='neardrop')return;
        const current=this.peers.get(peer.id);
        if(current&&current.publicKey===peer.publicKey&&current.host===peer.host){current.seen=Date.now();current.name=String(info.name||current.name).slice(0,80);}
      }));
    }finally{this.probingPeers=false;}
  }
  announce() {
    if(!this.udp)return; const data=Buffer.from(JSON.stringify(this.info()));
    try{this.udp.send(data,DISCOVERY_PORT,GROUP,()=>{});this.udp.send(data,DISCOVERY_PORT,'255.255.255.255',()=>{});}catch{}
  }
  async connect(address) {
    const m=/^(\d{1,3}(?:\.\d{1,3}){3})(?::(\d{1,5}))?$/.exec(String(address).trim());
    if(!m||!localIP(m[1]))throw new Error('Nhập IP nội bộ, ví dụ 192.168.1.5:45878');
    const port=Number(m[2]||45878); if(port<1||port>65535)throw new Error('Cổng không hợp lệ');
    const p=await this.request(m[1],port,'GET','/v1/info');
    if(p.app!=='neardrop'||p.version!==1||p.id===this.id)throw new Error('Địa chỉ này không phải thiết bị NearDrop khác');
    this.peers.set(p.id,{...p,host:m[1],port,seen:Date.now()+86400000}); return p;
  }
  request(host,port,method,url,data,pinnedKey) {
    return new Promise((resolve,reject)=>{
      const body=data===undefined?null:Buffer.from(JSON.stringify(data));
      const peer=[...this.peers.values()].find(p=>p.host===host&&p.port===port);const expected=pinnedKey||(peer?(this.favorites[peer.id]?.publicKey||this.recipients[peer.id]?.publicKey||peer.publicKey):null);
      const req=https.request({...agentOptions(expected),host,port,method,path:url,timeout:10000,headers:body?{'Content-Type':'application/json','Content-Length':body.length}:{}},res=>{
        let text='';res.on('data',d=>{text+=d;if(text.length>1048576)req.destroy(new Error('Phản hồi quá lớn'));});res.on('end',()=>{try{const value=JSON.parse(text);if(res.statusCode>=400)reject(new Error(value.error||'Thiết bị từ chối'));else resolve(value);}catch{reject(new Error('Phản hồi không hợp lệ'));}});res.on('error',reject);
      });req.on('timeout',()=>req.destroy(new Error('Không kết nối được thiết bị')));req.on('error',reject);req.end(body);
    });
  }
  async route(req,res) {
    const url=new URL(req.url,'http://localhost'); const p=url.pathname;
    const remote=(req.socket.remoteAddress||'').replace('::ffff:','');
    if(!req.socket.encrypted&&!['127.0.0.1','::1'].includes(remote))return json(res,403,{error:'Yêu cầu kết nối mã hóa'});
    if(!req.socket.encrypted&&p.startsWith('/v1/'))return json(res,403,{error:'Yêu cầu HTTPS'});
    if(req.headers.origin && req.headers.origin!==`http://127.0.0.1:${this.uiPort}`)return json(res,403,{error:'Origin không hợp lệ'});
    if(p.startsWith('/api/')) {
      if(!['127.0.0.1','::1'].includes(remote)||req.headers['x-neardrop-key']!==this.key)return json(res,403,{error:'Không có quyền'});
      if(p==='/api/state'&&req.method==='GET'){
        const snapshot=this.state(url.searchParams.get('compact')==='1');
        for(const peer of snapshot.peers)delete peer.seen;
        const payload=JSON.stringify(snapshot);
        const etag='"'+crypto.createHash('sha256').update(payload).digest('hex')+'"';
        res.setHeader('ETag',etag);res.setHeader('Cache-Control','no-store');
        if(req.headers['if-none-match']===etag){res.writeHead(304);return res.end();}
        res.setHeader('Content-Type','application/json; charset=utf-8');res.writeHead(200);return res.end(payload);
      }
      if(req.method!=='POST')return json(res,405,{error:'Method'});
      const body=await readJSON(req);
      if(p==='/api/chat'){await this.sendChat(body.peerId,body.text,body.recipientCode);return json(res,200,{ok:true});}
      if(p==='/api/chat-approve'){this.approveChat(body.id,body.pairingCode);return json(res,200,{ok:true});}
      if(p==='/api/chat-reject'){this.rejectChat(body.id);return json(res,200,{ok:true});}
      if(p==='/api/text'){await this.addText(body.text);return json(res,200,{ok:true});}
      if(p==='/api/folder'){await this.addFolder(body.path);return json(res,200,{ok:true});}
      if(p==='/api/diagnose')return json(res,200,await this.diagnose());
      if(p==='/api/history-file'){this.persistHistory();const t=this.archive.find(x=>x.id===body.id);const output=t?.outputs?.[0];if(!output||!fs.existsSync(output))throw Error('File không còn ở vị trí đã lưu');return json(res,200,{path:output});}
      if(p==='/api/select') {
        if(!Array.isArray(body.paths)||body.paths.length>1000)throw new Error('Danh sách file không hợp lệ');
        const files=[];for(const location of body.paths){const stat=await fsp.stat(location);if(!stat.isFile())continue;files.push({id:token(),name:path.basename(location),size:stat.size,path:location});}
        this.selected.push(...files); if(this.selected.length>1000)this.selected=this.selected.slice(0,1000);
      } else if(p==='/api/clear')this.selected=[];
      else if(p==='/api/remove')this.selected=this.selected.filter(f=>f.id!==body.id);
      else if(p==='/api/connect')await this.connect(body.address);
      else if(p==='/api/settings'){
        if(body.display)this.display={theme:body.display.theme,language:body.display.language};if(body.port!==undefined){if(!Number.isInteger(body.port)||body.port<1024||body.port>65535)throw Error("Cổng phải từ 1024 đến 65535");this.listenPort=body.port;}if(body.name)this.name=String(body.name).trim().slice(0,60)||this.name;
        if(body.downloadDir){await fsp.mkdir(body.downloadDir,{recursive:true});this.downloadDir=body.downloadDir;}
        this.saveSettings();this.announce();
      } else if(p==='/api/send') {
        const peer=this.peers.get(body.peerId);if(!peer)throw new Error('Thiết bị không còn trong mạng');
        const pinned=this.favorites[peer.id]?.paired?this.favorites[peer.id]:this.recipients[peer.id];if(!pinned){if(!peer.publicKey||String(body.recipientCode||'').replace(/[ -]/g,'').toUpperCase()!==pairingCode(peer.publicKey))throw new Error('Hãy nhập mã đối chiếu trong Cài đặt trên thiết bị nhận');this.recipients[peer.id]={publicKey:peer.publicKey,name:peer.name};this.saveSettings();}else if(pinned.publicKey!==peer.publicKey)throw new Error('Khóa thiết bị nhận đã thay đổi');
        if(!this.selected.length)throw new Error('Hãy chọn file trước');
        if([...this.transfers.values()].some(t=>t.direction==='out'&&['waiting','sending','verifying'].includes(t.status)))throw new Error('Hãy chờ lượt gửi hiện tại hoàn tất');
        const files=this.selected.slice();const t=this.newTransfer('out',peer.name,files);t.peer=peer;
        this.send(t).catch(e=>this.fail(t,e)); return json(res,200,{id:t.id});
      } else if(p==='/api/unfavorite'){delete this.favorites[body.id];this.saveSettings();
      } else if(p==='/api/accept') {
        const t=this.transfers.get(body.id);if(!t||t.direction!=='in'||t.status!=='waiting')throw new Error('Yêu cầu đã hết hạn');
        if(body.favorite&&!t.verifiedKey)throw new Error('Thiết bị gửi cần cập nhật NearDrop để thêm yêu thích');
        if(body.favorite&&String(body.pairingCode||'').replace(/[ -]/g,'').toUpperCase()!==pairingCode(t.verifiedKey))throw new Error('Mã không khớp. Xem mã trong Cài đặt trên chính thiết bị gửi.');
        await this.accept(t);
        if(body.favorite){this.favorites[t.deviceId]={name:t.deviceName,publicKey:t.verifiedKey,paired:true};this.saveSettings();}
      } else if(p==='/api/reject') {const t=this.transfers.get(body.id);if(t&&t.direction==='in'&&t.status==='waiting')t.status='rejected';}
      else if(p==='/api/cancel') {const t=this.transfers.get(body.id);if(t&&!['completed','rejected','failed','cancelled','expired'].includes(t.status)){t.status='cancelled';t.message='Đã hủy';t.request?.destroy(new Error('Đã hủy'));if(t.direction==='out')this.request(t.peer.host,t.peer.port,'POST','/v1/cancel',{id:t.id,secret:t.secret}).catch(()=>{});if(t.folder&&!t.busy)await fsp.rm(t.folder,{recursive:true,force:true});}}
      else throw new Error('Lệnh không tồn tại');
      return json(res,200,{ok:true});
    }
    if(!localIP(remote))return json(res,403,{error:'Chỉ dùng trong mạng nội bộ'});
    if(p==='/v1/chat'&&req.method==='POST'){return json(res,200,this.receiveChat(await readJSON(req),remote));}
    if(p==='/v1/info'&&req.method==='GET')return json(res,200,this.info());
    if(p==='/v1/offer'&&req.method==='POST') {
      const rate=this.rates.get(remote)||{time:Date.now(),count:0};if(Date.now()-rate.time>60000){rate.time=Date.now();rate.count=0;}if(++rate.count>12)return json(res,429,{error:'Quá nhiều yêu cầu. Thử lại sau một phút'});this.rates.set(remote,rate);if(this.rates.size>256)this.rates.delete(this.rates.keys().next().value);
      const b=await readJSON(req);
      if(!validFiles(b.files)||!b.device||typeof b.device.name!=='string'||!(/^[a-f0-9]{48}$/).test(b.device.id)||typeof b.device.publicKey!=='string'||b.device.publicKey.length>4096||!/^[a-f0-9]{48}$/.test(b.id)||!/^[a-f0-9]{48}$/.test(b.secret))throw new Error('Yêu cầu gửi không hợp lệ');
      if(b.recipientKey!==this.publicKey||!Number.isSafeInteger(b.timestamp)||Math.abs(Date.now()-b.timestamp)>120000||this.replays[b.id])throw new Error('Yêu cầu hết hạn hoặc sai thiết bị nhận');
      if(this.transfers.has(b.id))throw new Error('Yêu cầu bị trùng');
      if([...this.transfers.values()].filter(t=>t.direction==='in'&&['waiting','receiving','verifying'].includes(t.status)).length>=3)return json(res,429,{error:'Thiết bị đang bận'});
      const t=this.newTransfer('in',b.device.name.slice(0,80),b.files,b.id);t.secret=b.secret;t.remote=remote;t.hashes={};t.received=new Set();
      t.deviceId=b.device.id;
      try{if(b.device.publicKey&&b.signature&&crypto.verify('sha256',Buffer.from(offerMessage(b)),{key:Buffer.from(b.device.publicKey,'base64'),type:'spki',format:'der'},Buffer.from(b.signature,'base64')))t.verifiedKey=b.device.publicKey;}catch{}
      if(!t.verifiedKey){this.transfers.delete(t.id);throw new Error('Chữ ký người gửi không hợp lệ');}this.replays[b.id]=Date.now();for(const [id,time]of Object.entries(this.replays))if(Date.now()-time>180000)delete this.replays[id];this.saveSettings();
      const favorite=this.favorites[t.deviceId];if(favorite&&favorite.publicKey===t.verifiedKey&&favorite.name!==t.deviceName){favorite.name=t.deviceName;this.saveSettings();}
      if(t.total<=1073741824&&favorite?.paired&&favorite.publicKey===t.verifiedKey)await this.accept(t);
      return json(res,200,{status:t.status});
    }
    if(p==='/v1/status'&&req.method==='POST') {
      const b=await readJSON(req);const t=this.authenticate(b,remote);return json(res,200,{status:t.status,message:t.message||''});
    }
    if(p==='/v1/cancel'&&req.method==='POST') {
      const t=this.authenticate(await readJSON(req),remote);if(t.status!=='completed'){t.status='cancelled';t.message='Người gửi đã hủy';t.request?.destroy();if(!t.busy&&t.folder)await fsp.rm(t.folder,{recursive:true,force:true});}return json(res,200,{ok:true});
    }
    if(p==='/v1/upload'&&req.method==='POST') {
      const t=this.authenticate({id:req.headers['x-transfer-id'],secret:req.headers['x-transfer-secret']},remote);
      if(t.status!=='receiving'||t.busy)throw new Error('Chưa sẵn sàng nhận');
      const f=t.files.find(f=>f.id===req.headers['x-file-id']);if(!f||t.received.has(f.id)||Number(req.headers['content-length'])!==f.size)throw new Error('File hoặc kích thước không hợp lệ');
      t.busy=true;t.request=req;let count=0;const digest=crypto.createHash('sha256');
      const meter=new Transform({transform(chunk,enc,cb){if(t.status==='cancelled')return cb(new Error('Đã hủy'));count+=chunk.length;if(count>f.size)return cb(new Error('File vượt kích thước'));digest.update(chunk);t.transferred+=chunk.length;t.touched=Date.now();cb(null,chunk);}});
      try {
        req.setTimeout(30000,()=>req.destroy(new Error('Kết nối bị gián đoạn')));
        await pipeline(req,meter,fs.createWriteStream(path.join(t.folder,f.id),{flags:'wx'}));
        if(count!==f.size)throw new Error('File chưa nhận đủ');t.hashes[f.id]=digest.digest('hex');t.received.add(f.id);return json(res,200,{ok:true});
      }catch(e){this.fail(t,e);throw e;}finally{t.busy=false;if(t.status==='cancelled'&&t.folder)await fsp.rm(t.folder,{recursive:true,force:true});}
    }
    if(p==='/v1/finish'&&req.method==='POST') {
      const b=await readJSON(req);const t=this.authenticate(b,remote);
      if(t.status!=='receiving'||t.busy||t.received.size!==t.files.length)throw new Error('Chưa nhận đủ file');
      if(!t.files.every(f=>t.hashes[f.id]===b.hashes?.[f.id])){this.fail(t,new Error('Kiểm tra SHA-256 không khớp'));throw new Error('Kiểm tra SHA-256 không khớp');}
      t.status='verifying';const published=[];
      try{
        for(const f of t.files){if(t.status==='cancelled')throw new Error('Đã hủy');let stem=cleanName(f.name);if(/^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)/i.test(stem))stem='_'+stem;let output;for(let n=0;;n++){output=path.join(this.downloadDir,n?`${path.parse(stem).name} (${n})${path.extname(stem)}`:stem);try{await fsp.copyFile(path.join(t.folder,f.id),output,fs.constants.COPYFILE_EXCL);break;}catch(e){if(e.code!=='EEXIST')throw e;}}published.push(output);}
        if(t.status==='cancelled')throw new Error('Đã hủy');await fsp.rm(t.folder,{recursive:true,force:true});t.outputs=published;t.status='completed';this.persistHistory();t.message=`Đã lưu vào ${this.downloadDir}`;
      }catch(e){for(const file of published)await fsp.unlink(file).catch(()=>{});this.fail(t,e);throw e;}
      return json(res,200,{ok:true});
    }
    if(req.method==='GET'&&(p==='/'||['/index.html','/app.js','/style.css','/extras.js','/shend.svg'].includes(p))){
      const file=path.join(__dirname,'public',p==='/'?'index.html':p.slice(1));
      res.writeHead(200,{'Content-Type':p.endsWith('.svg')?'image/svg+xml':p.endsWith('.js')?'text/javascript; charset=utf-8':p.endsWith('.css')?'text/css; charset=utf-8':'text/html; charset=utf-8','Content-Security-Policy':"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'",'X-Content-Type-Options':'nosniff'});fs.createReadStream(file).pipe(res);return;
    }
    json(res,404,{error:'Không tìm thấy'});
  }
  newTransfer(direction,deviceName,files,id=token()) {
    const t={id,direction,deviceName,files,total:files.reduce((s,f)=>s+f.size,0),transferred:0,status:'waiting',createdAt:Date.now(),secret:token()};this.transfers.set(id,t);return t;
  }
  async accept(t){if(t.status!=='waiting'||t.accepting)throw new Error('Yêu cầu đã được xử lý');t.accepting=true;try{await fsp.mkdir(this.downloadDir,{recursive:true});const disk=await fsp.statfs(this.downloadDir);const reserved=[...this.transfers.values()].filter(x=>x!==t&&x.direction==='in'&&(x.accepting||['receiving','verifying'].includes(x.status))).reduce((n,x)=>n+x.total,0);if(disk.bavail*disk.bsize<t.total*2+reserved*2+104857600)throw new Error('Không đủ dung lượng trống');t.folder=await fsp.mkdtemp(path.join(this.root,'incoming-'));t.status='receiving';t.acceptedAt=Date.now();}finally{t.accepting=false;}}
  authenticate(b,remote) {
    const t=this.transfers.get(b.id);if(!t||t.direction!=='in'||t.secret!==b.secret||t.remote!==remote)throw new Error('Phiên gửi không hợp lệ');return t;
  }
  fail(t,e) {if(t.status!=='cancelled'){t.status='failed';t.message=e.message||'Truyền file thất bại';}if(t.folder)fsp.rm(t.folder,{recursive:true,force:true}).catch(()=>{});}
  async send(t) {
    const peer=t.peer;const call=(p,b)=>this.request(peer.host,peer.port,'POST',p,{id:t.id,secret:t.secret,...b},this.favorites[peer.id]?.publicKey||this.recipients[peer.id]?.publicKey||peer.publicKey);
    try {
      const offer={id:t.id,secret:t.secret,device:this.info(),recipientKey:peer.publicKey,timestamp:Date.now(),files:t.files.map(({id,name,size})=>({id,name,size}))};
      offer.signature=crypto.sign('sha256',Buffer.from(offerMessage(offer)),{key:Buffer.from(this.privateKey,'base64'),type:'pkcs8',format:'der'}).toString('base64');
      await call('/v1/offer',offer);
      const deadline=Date.now()+95000;let state='waiting';
      while(state==='waiting'){
        if(t.status==='cancelled')return;if(Date.now()>deadline)throw new Error('Thiết bị chưa xác nhận nhận file');
        await new Promise(r=>setTimeout(r,650));const remote=await call('/v1/status');state=remote.status;
      }
      if(t.status==='cancelled')return;
      if(state!=='receiving'){t.status=['rejected','expired','cancelled'].includes(state)?state:'failed';t.message=state==='rejected'?'Người nhận đã từ chối':'Yêu cầu nhận đã kết thúc';return;}
      t.status='sending';const hashes={};for(const f of t.files){if(t.status==='cancelled')return;hashes[f.id]=await this.upload(t,f);}
      if(t.status==='cancelled')return;t.status='verifying';await call('/v1/finish',{hashes});t.status='completed';t.message='Thiết bị đã nhận và kiểm tra đủ file';
    }catch(e){if(t.status!=='completed')call('/v1/cancel').catch(()=>{});throw e;}
  }
  upload(t,f) {
    return new Promise((resolve,reject)=>{
      let count=0;const hash=crypto.createHash('sha256');
      const req=https.request({...agentOptions(this.favorites[t.peer.id]?.publicKey||this.recipients[t.peer.id]?.publicKey||t.peer.publicKey),host:t.peer.host,port:t.peer.port,path:'/v1/upload',method:'POST',headers:{'Content-Length':f.size,'X-Transfer-Id':t.id,'X-Transfer-Secret':t.secret,'X-File-Id':f.id}},res=>{
        let text='';res.on('data',d=>text+=d);res.on('end',()=>{if(res.statusCode!==200)return reject(new Error('Thiết bị nhận không lưu được file'));if(count!==f.size)return reject(new Error('File nguồn đã thay đổi'));resolve(hash.digest('hex'));});res.on('error',reject);
      });t.request=req;req.setTimeout(30000,()=>req.destroy(new Error('Kết nối bị gián đoạn')));req.on('error',reject);
      const meter=new Transform({transform(chunk,enc,cb){if(t.status==='cancelled')return cb(new Error('Đã hủy'));count+=chunk.length;hash.update(chunk);t.transferred+=chunk.length;cb(null,chunk);}});
      pipeline(fs.createReadStream(f.path),meter,req).catch(reject);
    });
  }
  async close(){clearInterval(this.expiry);clearInterval(this.discoveryTimer);this.udp?.close();for(const t of this.transfers.values())t.request?.destroy();await new Promise(r=>{this.server.close(r);this.server.closeAllConnections();});await new Promise(r=>{this.uiServer.close(r);this.uiServer.closeAllConnections();});}
}
module.exports={NearDrop,validFiles,cleanName};
if(require.main===module){
  const option={};for(let n=2;n<process.argv.length;n++){if(process.argv[n]==='--data')option.dataDir=process.argv[++n];else if(process.argv[n]==='--port')option.port=Number(process.argv[++n]);}
  new NearDrop(option).start().then(app=>{console.log(JSON.stringify({port:app.uiPort,key:app.key}));const quit=()=>app.close().then(()=>process.exit());process.on('SIGTERM',quit);process.on('SIGINT',quit);}).catch(e=>{console.error(e);process.exit(1);});
}
