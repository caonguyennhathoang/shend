const {test,after,before}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs/promises');
const path=require('node:path');
const os=require('node:os');
const crypto=require('node:crypto');
const {NearDrop,validFiles,cleanName}=require('../server.cjs');
require('node:test').beforeEach(()=>{a?.rates.clear();b?.rates.clear();});
let root,a,b;
const plainFetch=global.fetch;
function fetch(url,options={}){if(!url.startsWith('https:'))return plainFetch(url,options);return new Promise((resolve,reject)=>{const req=require('node:https').request(url,{method:options.method||'GET',headers:options.headers,rejectUnauthorized:false},res=>{let text='';res.on('data',d=>text+=d);res.on('end',()=>resolve({status:res.statusCode,ok:res.statusCode<400,json:async()=>JSON.parse(text)}));});req.on('error',reject);req.end(options.body);});}

const sleep=ms=>new Promise(r=>setTimeout(r,ms));
async function wait(fn){for(let i=0;i<150;i++){const value=fn();if(value)return value;await sleep(50);}throw new Error('Timed out');}
async function api(app,route,data){if(route==='send'&&data.recipientCode===undefined){const other=app===a?b:a;data={...data,recipientCode:crypto.createHash('sha256').update(Buffer.from(other.publicKey,'base64')).digest('hex').slice(0,12)};}const res=await fetch(`http://127.0.0.1:${app.uiPort}/api/${route}`,{method:data===undefined?'GET':'POST',headers:{'X-NearDrop-Key':app.key,'Content-Type':'application/json'},body:data===undefined?undefined:JSON.stringify(data)});const result=await res.json();if(!res.ok)throw new Error(result.error);return result;}
async function wire(app,route,data,headers={}){if(route==='/v1/offer'&&data.signature===undefined){data.recipientKey=app.publicKey;data.timestamp=Date.now();data.device={...data.device,id:a.id,publicKey:a.publicKey};const msg=[data.device.id,data.device.name,data.recipientKey,String(data.timestamp),data.id,data.secret,...data.files.map(f=>`${f.id}:${f.size}:${Buffer.from(f.name).toString('base64')}`)].join('\n');data.signature=crypto.sign('sha256',Buffer.from(msg),{key:Buffer.from(a.privateKey,'base64'),type:'pkcs8',format:'der'}).toString('base64');}return fetch(`https://127.0.0.1:${app.port}${route}`,{method:'POST',headers:{'Content-Type':'application/json',...headers},body:JSON.stringify(data)});}
before(async()=>{root=await fs.mkdtemp(path.join(os.tmpdir(),'neardrop-test-'));a=await new NearDrop({dataDir:path.join(root,'a'),downloadDir:path.join(root,'a-files'),port:0,discovery:false}).start();b=await new NearDrop({dataDir:path.join(root,'b'),downloadDir:path.join(root,'b-files'),port:0,discovery:false}).start();await api(a,'connect',{address:`127.0.0.1:${b.port}`});await api(b,'connect',{address:`127.0.0.1:${a.port}`});});
after(async()=>{await a?.close();await b?.close();if(root)await fs.rm(root,{recursive:true,force:true});});
async function select(app,files){await api(app,'clear',{});const paths=[];for(const [name,data]of files){const p=path.join(root,name);await fs.mkdir(path.dirname(p),{recursive:true});await fs.writeFile(p,data);paths.push(p);}await api(app,'select',{paths});}
test('control API rejects missing token and foreign Origin',async()=>{
  assert.equal((await fetch(`http://127.0.0.1:${a.uiPort}/api/state`)).status,403);
  assert.equal((await fetch(`http://127.0.0.1:${a.uiPort}/api/state`,{headers:{'X-NearDrop-Key':a.key,Origin:'https://attacker.example'}})).status,403);
  const res=await api(a,'state');assert.equal(res.self.platform,'windows');
});
test('TLS encrypts transport and rejects mismatched pinned device key',async()=>{
  const tls=require('node:tls');const socket=tls.connect({port:b.port,host:'127.0.0.1',rejectUnauthorized:false,minVersion:'TLSv1.2'});await new Promise((resolve,reject)=>{socket.once('secureConnect',resolve);socket.once('error',reject);});assert.ok(['TLSv1.2','TLSv1.3'].includes(socket.getProtocol()));assert.ok(socket.getCipher().name);socket.destroy();
  const peer=a.peers.get(b.id);const original=peer.publicKey;peer.publicKey=a.publicKey;
  await assert.rejects(a.request('127.0.0.1',b.port,'GET','/v1/info'),/Khóa thiết bị đã thay đổi/);peer.publicKey=original;
  const http=require('node:http');await new Promise((resolve,reject)=>{const req=http.get(`http://127.0.0.1:${b.port}/v1/info`,res=>{res.resume();reject(new Error('Plain HTTP unexpectedly accepted'));});req.on('error',resolve);});
});
test('streams multiple files including Unicode names, binary, empty and duplicate names',async()=>{
  const payload=crypto.randomBytes(3*1024*1024+11);await select(a,[['source/ảnh thử.txt',Buffer.from('Xin chào Android 👋')],['source/binary.bin',payload],['source/empty.txt',Buffer.alloc(0)]]);
  const {id}=await api(a,'send',{peerId:b.id});await wait(()=>b.transfers.has(id));await api(b,'accept',{id});await wait(()=>a.transfers.get(id).status==='completed');
  assert.equal(b.transfers.get(id).status,'completed');assert.deepEqual(await fs.readFile(path.join(b.downloadDir,'binary.bin')),payload);assert.equal(await fs.readFile(path.join(b.downloadDir,'ảnh thử.txt'),'utf8'),'Xin chào Android 👋');assert.equal((await fs.stat(path.join(b.downloadDir,'empty.txt'))).size,0);
  const second=await api(a,'send',{peerId:b.id});await wait(()=>b.transfers.has(second.id));await api(b,'accept',{id:second.id});await wait(()=>a.transfers.get(second.id).status==='completed');assert.deepEqual(await fs.readFile(path.join(b.downloadDir,'binary (1).bin')),payload);
});
test('reverse direction and receiver rejection',async()=>{
  await select(b,[['reverse.txt',Buffer.from('PC sang PC')]]);const {id}=await api(b,'send',{peerId:a.id});await wait(()=>a.transfers.has(id));await api(a,'accept',{id});await wait(()=>b.transfers.get(id).status==='completed');assert.equal(await fs.readFile(path.join(a.downloadDir,'reverse.txt'),'utf8'),'PC sang PC');
  const next=await api(b,'send',{peerId:a.id});await wait(()=>a.transfers.has(next.id));await api(a,'reject',{id:next.id});await wait(()=>b.transfers.get(next.id).status==='rejected');
});
test('sender cancellation while waiting propagates',async()=>{
  const {id}=await api(a,'send',{peerId:b.id});await wait(()=>b.transfers.has(id));await api(a,'cancel',{id});await wait(()=>b.transfers.get(id).status==='cancelled');assert.equal(a.transfers.get(id).status,'cancelled');
});
test('invalid files and path traversal cannot escape the receive folder',async()=>{
  assert.equal(validFiles([{id:'../bad',name:'a',size:1}]),false);assert.equal(validFiles([{id:'a',name:'a',size:-1}]),false);assert.equal(validFiles([{id:'a',name:'a',size:1},{id:'a',name:'b',size:1}]),false);assert.equal(cleanName('../../danger.txt'),'danger.txt');assert.equal(cleanName('..\\..\\danger.txt'),'danger.txt');
  const res=await wire(b,'/v1/offer',{id:'0'.repeat(48),secret:'1'.repeat(48),device:{name:'Attacker'},files:[{id:'../../escape',name:'x',size:1}]});assert.equal(res.status,400);
});
test('unaccepted upload, wrong secret, and checksum mismatch are rejected',async()=>{
  const id=crypto.randomBytes(24).toString('hex'),secret=crypto.randomBytes(24).toString('hex');const offer={id,secret,device:{name:'Test'},files:[{id:'safe',name:'checksum.txt',size:3}]};assert.equal((await wire(b,'/v1/offer',offer)).status,200);
  let res=await fetch(`https://127.0.0.1:${b.port}/v1/upload`,{method:'POST',headers:{'X-Transfer-Id':id,'X-Transfer-Secret':secret,'X-File-Id':'safe'},body:'abc'});assert.equal(res.status,400);
  await api(b,'accept',{id});assert.equal((await wire(b,'/v1/status',{id,secret:'wrong'})).status,400);
  res=await fetch(`https://127.0.0.1:${b.port}/v1/upload`,{method:'POST',headers:{'X-Transfer-Id':id,'X-Transfer-Secret':secret,'X-File-Id':'safe'},body:'abc'});assert.equal(res.status,200);
  assert.equal((await wire(b,'/v1/finish',{id,secret,hashes:{safe:'wrong'}})).status,400);assert.equal(b.transfers.get(id).status,'failed');await assert.rejects(fs.access(path.join(b.downloadDir,'checksum.txt')));
});
test('oversized uploads are refused, no data is published, and receiver can cancel',async()=>{
  const id=crypto.randomBytes(24).toString('hex'),secret=crypto.randomBytes(24).toString('hex');await wire(a,'/v1/offer',{id,secret,device:{name:'Test'},files:[{id:'one',name:'too-big.txt',size:1}]});await api(a,'accept',{id});
  const res=await fetch(`https://127.0.0.1:${a.port}/v1/upload`,{method:'POST',headers:{'X-Transfer-Id':id,'X-Transfer-Secret':secret,'X-File-Id':'one'},body:'too much'});assert.equal(res.status,400);await api(a,'cancel',{id});assert.equal(a.transfers.get(id).status,'cancelled');await assert.rejects(fs.access(path.join(a.downloadDir,'too-big.txt')));
});
test('connection loss during upload fails the session and never publishes a partial file',async()=>{
  const net=require('node:net');const id=crypto.randomBytes(24).toString('hex'),secret=crypto.randomBytes(24).toString('hex');
  await wire(b,'/v1/offer',{id,secret,device:{name:'Interrupted sender'},files:[{id:'broken',name:'partial.bin',size:1000000}]});await api(b,'accept',{id});
  const socket=require('node:tls').connect({port:b.port,host:'127.0.0.1',rejectUnauthorized:false});await new Promise(r=>socket.once('secureConnect',r));socket.write(`POST /v1/upload HTTP/1.1\r\nHost: localhost\r\nContent-Length: 1000000\r\nX-Transfer-Id: ${id}\r\nX-Transfer-Secret: ${secret}\r\nX-File-Id: broken\r\n\r\nshort`);await sleep(80);socket.destroy();
  await wait(()=>b.transfers.get(id).status==='failed');await assert.rejects(fs.access(path.join(b.downloadDir,'partial.bin')));
});
test('favorites auto-receive only valid signed devices, survive restart, and can be removed',async()=>{
  await select(a,[['favorite.txt',Buffer.from('trusted sender')]]);
  const first=await api(a,'send',{peerId:b.id});await wait(()=>b.transfers.has(first.id));assert.equal(b.transfers.get(first.id).status,'waiting');assert.ok(b.transfers.get(first.id).verifiedKey);
  await assert.rejects(api(b,'accept',{id:first.id,favorite:true,pairingCode:'WRONG'}),/Mã không khớp/);assert.equal(b.transfers.get(first.id).status,'waiting');await api(b,'accept',{id:first.id,favorite:true,pairingCode:(await api(a,'state')).self.pairingCode});await wait(()=>a.transfers.get(first.id).status==='completed');
  assert.equal((await api(b,'state')).favorites[0].id,a.id);
  const restored=new NearDrop({dataDir:b.root,port:0,discovery:false});assert.equal(restored.favorites[a.id].publicKey,a.publicKey);
  const next=await api(a,'send',{peerId:b.id});await wait(()=>a.transfers.get(next.id).status==='completed');assert.equal(b.transfers.get(next.id).status,'completed');
  const spoofId=crypto.randomBytes(24).toString('hex'),secret=crypto.randomBytes(24).toString('hex');await wire(b,'/v1/offer',{id:spoofId,secret,device:{id:a.id,name:a.name,publicKey:a.publicKey},signature:'forged',files:[{id:'safe',name:'spoof.txt',size:1}]});assert.equal(b.transfers.has(spoofId),false);
  await api(b,'unfavorite',{id:a.id});assert.equal((await api(b,'state')).favorites.length,0);
  const last=await api(a,'send',{peerId:b.id});await wait(()=>b.transfers.has(last.id));assert.equal(b.transfers.get(last.id).status,'waiting');await api(b,'reject',{id:last.id});await wait(()=>a.transfers.get(last.id).status==='rejected');
});
test('unknown recipients need code before metadata is sent',async()=>{
 delete a.recipients[b.id];delete a.favorites[b.id];
 await assert.rejects(api(a,'send',{peerId:b.id,recipientCode:''}),/mã đối chiếu/);
 await assert.rejects(api(a,'send',{peerId:b.id,recipientCode:'WRONG'}),/mã đối chiếu/);
 assert.equal(a.recipients[b.id],undefined);
});
test('DPAPI migration keeps identity and favorites while removing plaintext private key',async()=>{
 if(process.platform!=='win32')return;
 const folder=path.join(root,'migration');await fs.mkdir(folder);const old={id:a.id,name:'Old name',privateKey:a.privateKey,publicKey:a.publicKey,favorites:{[b.id]:{name:'Phone',publicKey:b.publicKey,paired:true}}};
 await fs.writeFile(path.join(folder,'settings.json'),JSON.stringify(old));
 const migrated=new NearDrop({dataDir:folder,port:0,discovery:false});const stored=JSON.parse(await fs.readFile(path.join(folder,'settings.json')));
 assert.equal(stored.privateKey,undefined);assert.ok(stored.protectedKey);assert.equal(migrated.publicKey,old.publicKey);assert.equal(migrated.id,old.id);assert.deepEqual(migrated.favorites,old.favorites);
 const restarted=new NearDrop({dataDir:folder,port:0,discovery:false});assert.equal(restarted.privateKey,a.privateKey);assert.equal(restarted.favorites[b.id].publicKey,b.publicKey);
});
test('authenticated rename updates favorite, forged discovery cannot update it',async()=>{
 a.favorites[b.id]={name:'Test phone',publicKey:b.publicKey,paired:true};a.saveSettings();
 await api(b,'settings',{name:'Điện thoại của tôi'});a.peers.get(b.id).name='Tên giả';
 await a.refreshFavorite(b.id);assert.equal(a.favorites[b.id].name,'Điện thoại của tôi');
 a.favorites[b.id].checked=0;a.peers.get(b.id).port=a.port;
 await a.refreshFavorite(b.id);assert.equal(a.favorites[b.id].name,'Điện thoại của tôi');a.peers.get(b.id).port=b.port;
});
test('favorite files above 1 GiB require manual confirmation, signed requests cannot be replayed after restart',async()=>{
 b.favorites[a.id]={name:a.name,publicKey:a.publicKey,paired:true};b.saveSettings();
 const offer={id:crypto.randomBytes(24).toString('hex'),secret:crypto.randomBytes(24).toString('hex'),device:{name:a.name},files:[{id:'large',name:'large.bin',size:1073741825}]};
 assert.equal((await wire(b,'/v1/offer',offer)).status,200);assert.equal(b.transfers.get(offer.id).status,'waiting');await api(b,'reject',{id:offer.id});
 assert.equal((await wire(b,'/v1/offer',offer)).status,400);
 const restored=new NearDrop({dataDir:b.root,port:0,discovery:false});assert.ok(restored.replays[offer.id]);
});
test('rate limit throttles repeated offers',async()=>{
 for(let i=0;i<12;i++){const res=await wire(b,'/v1/offer',{signature:'bad'});assert.equal(res.status,400);}
 assert.equal((await wire(b,'/v1/offer',{signature:'bad'})).status,429);
});
test('unchanged UI state returns 304 only after authentication and changes invalidate it',async()=>{
 const url='http://127.0.0.1:'+a.uiPort+'/api/state?compact=1',headers={'X-NearDrop-Key':a.key};
 const first=await plainFetch(url,{headers});assert.equal(first.status,200);const tag=first.headers.get('etag');assert.ok(tag);await first.text();
 assert.equal((await plainFetch(url,{headers:{...headers,'If-None-Match':tag}})).status,304);
 assert.equal((await plainFetch(url,{headers:{'If-None-Match':tag}})).status,403);
 await api(a,'text',{text:'cache invalidation'});
 const changed=await plainFetch(url,{headers:{...headers,'If-None-Match':tag}});assert.equal(changed.status,200);assert.notEqual(changed.headers.get('etag'),tag);await changed.text();await api(a,'clear',{});
});
test('known peer HTTPS fallback restores expired discovery only for matching identity',async()=>{
 const peer=a.peers.get(b.id);peer.seen=Date.now()-20000;
 await a.refreshKnownPeers();assert.ok(Date.now()-peer.seen<2000);
 peer.seen=Date.now()-20000;const originalId=peer.id;
 const originalRequest=a.request;
 a.request=async()=>({...b.info(),id:'f'.repeat(48)});
 await a.refreshKnownPeers();assert.ok(Date.now()-peer.seen>=20000);
 a.request=originalRequest;assert.equal(peer.id,originalId);
});
test('UI snapshots omit private material and unnecessary chat keys or archived paths',async()=>{
 const message={id:'privacy-test',peerId:b.id,peerName:'peer',publicKey:b.publicKey,direction:'in',text:'hello',createdAt:Date.now(),status:'received'};a.chats.push(message);
 a.archive.push({id:'privacy-history',direction:'in',deviceName:'peer',files:[],status:'completed',outputs:['private-local-path']});
 const snapshot=a.state(),serialized=JSON.stringify(snapshot);
 assert.equal(snapshot.chats.find(m=>m.id==='privacy-test').publicKey,undefined);
 assert.equal(snapshot.transfers.find(t=>t.id==='privacy-history').outputs,undefined);
 assert.ok(!serialized.includes(a.privateKey));assert.ok(!serialized.includes(a.key));assert.ok(!serialized.includes('private-local-path'));
 assert.deepEqual(Object.keys(a.info()).sort(),['app','id','name','platform','port','protocol','publicKey','version'].sort());
 a.chats=a.chats.filter(m=>m.id!=='privacy-test');a.archive=a.archive.filter(m=>m.id!=='privacy-history');
});
test('LAN error responses do not expose filesystem error paths',async()=>{
 const original=a.receiveChat;
 try{
  a.receiveChat=()=>{const error=new Error('ENOENT: private-local-filesystem-path');error.code='ENOENT';throw error;};
  const response=await wire(a,'/v1/chat',{});assert.equal(response.status,400);assert.ok(!(await response.json()).error.includes('private-local-filesystem-path'));
 }finally{a.receiveChat=original;}
});
