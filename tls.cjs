const forge=require('node-forge');
const crypto=require('node:crypto');
const tls=require('node:tls');
function certificate(privateKey){
 const key=crypto.createPrivateKey({key:Buffer.from(privateKey,'base64'),type:'pkcs8',format:'der'}).export({type:'pkcs1',format:'pem'});
 const priv=forge.pki.privateKeyFromPem(key),cert=forge.pki.createCertificate();cert.publicKey=forge.pki.setRsaPublicKey(priv.n,priv.e);
 cert.serialNumber='01'+crypto.randomBytes(15).toString('hex');cert.validity.notBefore=new Date(Date.now()-86400000);cert.validity.notAfter=new Date(Date.now()+10*365*86400000);
 cert.setSubject([{name:'commonName',value:'NearDrop'}]);cert.setIssuer(cert.subject.attributes);cert.setExtensions([{name:'basicConstraints',cA:false},{name:'keyUsage',digitalSignature:true,keyEncipherment:true},{name:'extKeyUsage',serverAuth:true}]);cert.sign(priv,forge.md.sha256.create());
 return {key,cert:forge.pki.certificateToPem(cert),minVersion:'TLSv1.2'};
}
function agentOptions(expected){const agent=new (require('node:https').Agent)({keepAlive:false});agent.createConnection=function(options,cb){const socket=tls.connect({...options,rejectUnauthorized:false,minVersion:'TLSv1.2'},()=>{
 try{const cert=socket.getPeerX509Certificate();const actual=cert.publicKey.export({type:'spki',format:'der'}).toString('base64');if(expected&&actual!==expected&&!cert.verify(crypto.createPublicKey({key:Buffer.from(expected,'base64'),type:'spki',format:'der'})))throw new Error('Khóa thiết bị đã thay đổi. Hãy ghép đôi lại.');const now=Date.now();if(now<Date.parse(cert.validFrom)||now>Date.parse(cert.validTo))throw new Error('Chứng chỉ hết hạn');socket.removeListener('error',onError);cb(null,socket);}catch(e){socket.destroy();cb(e);}});function onError(e){cb(e);}socket.once('error',onError);return undefined;};return {agent};}
module.exports={certificate,agentOptions};
