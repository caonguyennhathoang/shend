const {test}=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs/promises'),os=require('node:os'),path=require('node:path'),crypto=require('node:crypto');
const {NearDrop}=require('../server.cjs'),{canonical}=require('../chat.cjs');
const code=key=>crypto.createHash('sha256').update(Buffer.from(key,'base64')).digest('hex').slice(0,12).toUpperCase();
test('chat supports pairing approval, bidirectional Unicode, restart and authenticated replay deduplication',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'shend-chat-'));let a,b;
 try{
  a=await new NearDrop({dataDir:path.join(root,'a'),port:0,discovery:false}).start();b=await new NearDrop({dataDir:path.join(root,'b'),port:0,discovery:false}).start();
  await a.connect('127.0.0.1:'+b.port);await b.connect('127.0.0.1:'+a.port);
  await assert.rejects(a.sendChat(b.id,'hello','wrong'));
  await a.sendChat(b.id,'Tiếng Việt\nhttps://example.com/?x=1&y=2',code(b.publicKey));
  assert.equal(a.chats[0].status,'pending-remote');assert.equal(b.chats[0].status,'pending');
  assert.throws(()=>b.approveChat(b.chats[0].id,'wrong'));
  b.approveChat(b.chats[0].id,code(a.publicKey));
  await b.sendChat(a.id,'Đã nhận 👋','');assert.equal(a.chats.at(-1).text,'Đã nhận 👋');assert.equal(a.chats.at(-1).status,'received');
  const body={id:crypto.randomBytes(24).toString('hex'),device:a.info(),recipientKey:b.publicKey,timestamp:Date.now(),text:'duplicate-safe'};
  const sign=x=>crypto.sign('sha256',canonical(x),{key:Buffer.from(a.privateKey,'base64'),type:'pkcs8',format:'der'}).toString('base64');body.signature=sign(body);
  b.receiveChat(body,'127.0.0.1');const count=b.chats.length;b.receiveChat(body,'127.0.0.1');assert.equal(b.chats.length,count);
  assert.throws(()=>b.receiveChat({...body,text:'tampered'},'127.0.0.1'));
  const wrong={...body,id:crypto.randomBytes(24).toString('hex'),recipientKey:a.publicKey};wrong.signature=sign(wrong);assert.throws(()=>b.receiveChat(wrong,'127.0.0.1'));
  const stale={...body,id:crypto.randomBytes(24).toString('hex'),timestamp:Date.now()-180000};stale.signature=sign(stale);assert.throws(()=>b.receiveChat(stale,'127.0.0.1'));
  await assert.rejects(a.sendChat(b.id,'x'.repeat(65537),''));
  const other=new NearDrop({dataDir:b.root,port:0,discovery:false});assert.equal(other.chats.length,b.chats.length);assert.equal(other.publicKey,b.publicKey);
 }finally{await a?.close();await b?.close();await fs.rm(root,{recursive:true,force:true});}
});
test('chat unknown senders are bounded and cannot replace paired identities',async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'shend-chat-'));let a,b;
 try{
  a=await new NearDrop({dataDir:path.join(root,'a'),port:0,discovery:false}).start();b=await new NearDrop({dataDir:path.join(root,'b'),port:0,discovery:false}).start();await a.connect('127.0.0.1:'+b.port);
  await a.sendChat(b.id,'first',code(b.publicKey));await assert.rejects(a.sendChat(b.id,'second',''));
  assert.equal(b.chats.length,1);b.rejectChat(b.chats[0].id);assert.equal(b.chats.length,0);
  b.recipients[a.id]={publicKey:b.publicKey};b.saveSettings();await assert.rejects(a.sendChat(b.id,'impostor',''));
 }finally{await a?.close();await b?.close();await fs.rm(root,{recursive:true,force:true});}
});
