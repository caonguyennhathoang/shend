'use strict';
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto');
const canonical=b=>Buffer.from(['chat-v1',b.device.id,b.device.name,b.recipientKey,String(b.timestamp),b.id,Buffer.from(b.text,'utf8').toString('base64')].join('\n'));
const code=key=>crypto.createHash('sha256').update(Buffer.from(key,'base64')).digest('hex').slice(0,12).toUpperCase();
module.exports=function(app){
 const file=path.join(app.root,'chat.json');
 try{app.chats=JSON.parse(fs.readFileSync(file,'utf8'));}catch{app.chats=[];}
 app.chats=app.chats.slice(-200);const rates=new Map();
 function save(){let bytes=0;const keep=[];for(let i=app.chats.length-1;i>=0;i--){const message=app.chats[i];bytes+=Buffer.byteLength(JSON.stringify(message));if(keep.length>=200||bytes>1048576)break;keep.unshift(message);}app.chats=keep;fs.writeFileSync(file+'.tmp',JSON.stringify(keep));fs.renameSync(file+'.tmp',file);}
 function pinned(id){return app.favorites[id]?.paired?app.favorites[id]:app.recipients[id];}
 app.sendChat=async(id,text,recipientCode)=>{
   if(typeof text!=='string'||!text.trim()||Buffer.byteLength(text)>65536)throw Error('Tin nhắn phải có nội dung, tối đa 64 KB');
   const peer=app.peers.get(id);if(!peer)throw Error('Thiết bị chưa kết nối');const pin=pinned(id);
   if(pin&&pin.publicKey!==peer.publicKey)throw Error('Khóa thiết bị nhận đã thay đổi');
   if(!pin){if(!peer.publicKey||String(recipientCode||'').replace(/[ -]/g,'').toUpperCase()!==code(peer.publicKey))throw Error('Nhập mã đối chiếu trên thiết bị nhận');app.recipients[id]={publicKey:peer.publicKey,name:peer.name};app.saveSettings();}
   const body={id:crypto.randomBytes(24).toString('hex'),device:app.info(),recipientKey:peer.publicKey,timestamp:Date.now(),text};
   body.signature=crypto.sign('sha256',canonical(body),{key:Buffer.from(app.privateKey,'base64'),type:'pkcs8',format:'der'}).toString('base64');
   const message={id:body.id,peerId:id,peerName:peer.name,publicKey:peer.publicKey,direction:'out',text,createdAt:Date.now(),status:'sending'};app.chats.push(message);save();
   try{const result=await app.request(peer.host,peer.port,'POST','/v1/chat',body,peer.publicKey);message.status=result.pending?'pending-remote':'delivered';save();return result;}catch(error){message.status='failed';message.error=error.message;save();throw error;}
 };
 app.receiveChat=(body,remote)=>{
   if(!body||!body.device||typeof body.text!=='string'||!body.text.trim()||Buffer.byteLength(body.text)>65536||!/^([a-f0-9]{48})$/.test(body.id)||!/^([a-f0-9]{48})$/.test(body.device.id)||typeof body.device.name!=='string'||body.device.name.length>80||typeof body.device.publicKey!=='string'||body.device.publicKey.length>4096||body.recipientKey!==app.publicKey||!Number.isSafeInteger(body.timestamp)||Math.abs(Date.now()-body.timestamp)>120000)throw Error('Tin nhắn không hợp lệ hoặc đã hết hạn');
   const pin=pinned(body.device.id);if(pin&&pin.publicKey!==body.device.publicKey)throw Error('Khóa người gửi đã thay đổi');
   const key=crypto.createPublicKey({key:Buffer.from(body.device.publicKey,'base64'),type:'spki',format:'der'});if(!crypto.verify('sha256',canonical(body),key,Buffer.from(body.signature||'','base64')))throw Error('Chữ ký tin nhắn không hợp lệ');
   const old=app.chats.find(m=>m.id===body.id);if(old){if(old.direction!=='in'||old.publicKey!==body.device.publicKey||old.text!==body.text)throw Error('Mã tin nhắn bị trùng');return {ok:true,pending:old.status==='pending'};}
   let rate=rates.get(remote);if(!rate||Date.now()-rate.time>60000){rate={time:Date.now(),count:0};rates.set(remote,rate);}if(++rate.count>30)throw Error('Gửi quá nhiều tin nhắn');if(rates.size>256)rates.delete(rates.keys().next().value);
   if(!pin&&(app.chats.some(m=>m.direction==='in'&&m.peerId===body.device.id&&m.status==='pending')||app.chats.filter(m=>m.status==='pending').length>=3))throw Error('Hãy chờ người nhận xác nhận trò chuyện');
   app.chats.push({id:body.id,peerId:body.device.id,peerName:body.device.name,publicKey:body.device.publicKey,direction:'in',text:body.text,createdAt:Date.now(),status:pin?'received':'pending'});save();return {ok:true,pending:!pin};
 };
 app.approveChat=(id,pairingCode)=>{const message=app.chats.find(m=>m.id===id&&m.direction==='in'&&m.status==='pending');if(!message)throw Error('Yêu cầu không còn tồn tại');if(String(pairingCode||'').replace(/[ -]/g,'').toUpperCase()!==code(message.publicKey))throw Error('Mã thiết bị gửi không khớp');const pin=pinned(message.peerId);if(pin&&pin.publicKey!==message.publicKey)throw Error('Khóa thiết bị đã thay đổi');app.recipients[message.peerId]={publicKey:message.publicKey,name:message.peerName};app.saveSettings();message.status='received';save();};
 app.rejectChat=id=>{app.chats=app.chats.filter(m=>!(m.id===id&&m.direction==='in'&&m.status==='pending'));save();};
};
module.exports.canonical=canonical;
