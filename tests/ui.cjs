// Development-only UI smoke check. Uses the existing local Playwright install.
const {chromium}=require('playwright-core');
const {NearDrop}=require('../server.cjs');
const fs=require('node:fs/promises');const os=require('node:os');const path=require('node:path');const assert=require('node:assert/strict');
(async()=>{
 const root=await fs.mkdtemp(path.join(os.tmpdir(),'neardrop-ui-'));
 const app=await new NearDrop({dataDir:root,port:0,discovery:false}).start();
 const browser=await chromium.launch({executablePath:'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1200,height:850}});const errors=[];page.on('pageerror',e=>errors.push(e.message));
  await page.goto(`http://127.0.0.1:${app.uiPort}/#key=${app.key}`);await page.waitForFunction(()=>document.querySelector('#selfName').textContent!=='Đang khởi động…');
  assert.equal(await page.locator('#emptyDevices').isVisible(),true);
  await page.screenshot({path:path.join(__dirname,'../build/desktop.png'),fullPage:true});
  await page.locator('#rename').click();await page.locator('#dialogInput').fill('Máy của An');await page.locator('#dialogSubmit').click();await page.waitForFunction(()=>document.querySelector('#selfName').textContent==='Máy của An');
  await page.locator('[data-tab=settings]').click();assert.equal(await page.locator('#settingsView').isVisible(),true);
  await page.locator('#theme').selectOption('dark');assert.equal(await page.locator('html').getAttribute('data-theme'),'dark');await page.screenshot({path:path.join(__dirname,'../build/settings-dark.png'),fullPage:true});await page.locator('#theme').selectOption('light');await page.locator('[data-tab=activity]').click();assert.equal(await page.locator('#emptyHistory').isVisible(),true);
  await page.locator('[data-tab=send]').click();await page.setViewportSize({width:390,height:844});
  await page.screenshot({path:path.join(__dirname,'../build/mobile.png'),fullPage:true});
  assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true,'No horizontal overflow at 390px');
  await page.setViewportSize({width:320,height:740});assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true,'No horizontal overflow at 320px');
  await page.locator('#compose').click();await page.locator('#textContent').fill('Hello NearDrop');await page.locator('#textForm .primary-button').click();await page.waitForFunction(()=>document.querySelector('#fileSummary').textContent.includes('1 file'));assert.equal(app.selected[0].name,'Ghi chú.txt');await page.screenshot({path:path.join(__dirname,'../build/mobile-features.png'),fullPage:true});
  const file=path.join(root,'ảnh demo.txt');await fs.writeFile(file,'Hello');app.selected=[{id:'demo',name:'ảnh demo.txt',size:5,path:file}];
  const t=app.newTransfer('in','Điện thoại thử nghiệm',[{id:'one',name:'Tài liệu.txt',size:12}]);
  await page.waitForSelector('[data-accept]');await page.locator('[data-reject]').click();await page.waitForFunction(()=>document.querySelector('#incoming').hidden);assert.equal(t.status,'rejected');
  assert.deepEqual(errors,[]);console.log('PASS: desktop/mobile UI, rename, navigation, incoming rejection, no overflow at 320/390px, no JavaScript errors.');
 }finally{await browser.close();await app.close();await fs.rm(root,{recursive:true,force:true});}
})().catch(e=>{console.error(e);process.exitCode=1;});
