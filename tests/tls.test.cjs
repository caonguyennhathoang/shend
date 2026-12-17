const {test}=require('node:test');
const assert=require('node:assert/strict');
const crypto=require('node:crypto');
const https=require('node:https');
const forge=require('node-forge');
const {agentOptions}=require('../tls.cjs');

function identity(){return crypto.generateKeyPairSync('rsa',{modulusLength:2048});}
function publicKey(key){return key.export({type:'spki',format:'der'}).toString('base64');}
function signedCertificate(transport,issuer,expired=false){
  const cert=forge.pki.createCertificate();
  cert.publicKey=forge.pki.publicKeyFromPem(transport.publicKey.export({type:'spki',format:'pem'}));
  cert.serialNumber='01';
  cert.validity.notBefore=new Date(Date.now()-86400000);
  cert.validity.notAfter=new Date(Date.now()+(expired?-3600000:86400000));
  cert.setSubject([{name:'commonName',value:'Test transport'}]);
  cert.setIssuer([{name:'commonName',value:'Test identity'}]);
  cert.sign(forge.pki.privateKeyFromPem(issuer.privateKey.export({type:'pkcs1',format:'pem'})),forge.md.sha256.create());
  return forge.pki.certificateToPem(cert);
}
function request(port,expected){return new Promise((resolve,reject)=>{
  const req=https.get({host:'127.0.0.1',port,...agentOptions(expected)},res=>{res.resume();res.on('end',()=>resolve(res.statusCode));});
  req.on('error',reject);
});}
test('transport certificates require the pinned identity signature; expiry and impostors are rejected',async()=>{
  const owner=identity(),transport=identity(),stranger=identity();
  assert.notEqual(publicKey(owner.publicKey),publicKey(stranger.publicKey),'Installations have independent keys');
  const server=https.createServer({key:transport.privateKey.export({type:'pkcs8',format:'pem'}),cert:signedCertificate(transport,owner),minVersion:'TLSv1.2'},(req,res)=>res.end('test'));
  await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
  try{
    assert.equal(await request(server.address().port,publicKey(owner.publicKey)),200);
    await assert.rejects(request(server.address().port,publicKey(stranger.publicKey)),/Khóa thiết bị đã thay đổi/);
    server.setSecureContext({key:transport.privateKey.export({type:'pkcs8',format:'pem'}),cert:signedCertificate(transport,stranger)});
    await assert.rejects(request(server.address().port,publicKey(owner.publicKey)),/Khóa thiết bị đã thay đổi/);
    server.setSecureContext({key:transport.privateKey.export({type:'pkcs8',format:'pem'}),cert:signedCertificate(transport,owner,true)});
    await assert.rejects(request(server.address().port,publicKey(owner.publicKey)),/Chứng chỉ hết hạn/);
  }finally{await new Promise(resolve=>server.close(resolve));}
});
