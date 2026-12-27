// Local browser smoke test; install playwright separately for rerun.
const {chromium}=require('playwright'), assert=require('node:assert/strict'), fs=require('node:fs');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||undefined,headless:true,args:['--no-sandbox']});
 try{
 const page=await browser.newPage({viewport:{width:1400,height:1050},acceptDownloads:true});
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 const base=process.env.CLOSEFLOW_URL||'http://127.0.0.1:5087';
 await page.goto(base);await page.locator('#start').waitFor();await page.waitForFunction(()=>!document.querySelector('#start').disabled&&document.querySelector('#steps').children.length===4);
 // Fresh period: inject failure, check no output, reload to verify persistence, retry, complete, download financial report.
 await page.locator('#failure').check();await page.locator('#start').click();await page.locator('#runall').click();
 await page.waitForFunction(()=>document.querySelector('#status').textContent.includes('failed'));
 assert.equal(await page.locator('#revenue').textContent(),'—');assert.match(await page.locator('#notifications').textContent(),/No outbox/);
 assert.match(await page.locator('#attempt').textContent(),/1\/4 checkpoints/);
 await page.reload();await page.waitForFunction(()=>document.querySelector('#status').textContent.includes('failed'));
 await page.screenshot({path:'docs/closeflow-failed.png',fullPage:true});
 await page.locator('#retry').click();await page.locator('#runall').click();await page.waitForFunction(()=>document.querySelector('#status').textContent==='Completed');
 assert.equal(await page.locator('#revenue').textContent(),'$21,000.00');assert.equal(await page.locator('#expense').textContent(),'$8,100.00');assert.equal(await page.locator('#income').textContent(),'$12,900.00');assert.equal(await page.locator('#balance').textContent(),'Balanced');
 assert.equal(await page.locator('.notification').count(),1);assert.match(await page.locator('#attempt').textContent(),/2 attempts/);assert.equal(await page.locator('#start').isDisabled(),true);
 const dl=page.waitForEvent('download');await page.locator('#download').click();const download=await dl;assert.equal(download.suggestedFilename(),'closeflow-2026-11.csv');assert.match(fs.readFileSync(await download.path(),'utf8'),/2026-11,21000,8100,12900,29100,29100,5,Synthetic/);
 await page.screenshot({path:'docs/closeflow-completed.png',fullPage:true});
 // A second period is independent; switching back restores the persisted completed run.
 await page.locator('#period').fill('2026-10');await page.waitForFunction(()=>document.querySelector('#periodTitle').textContent==='2026-10');assert.equal(await page.locator('#status').textContent(),'Not started');await page.locator('#period').fill('2026-11');await page.waitForFunction(()=>document.querySelector('#status').textContent==='Completed');assert.equal(await page.locator('.notification').count(),1);
 await page.setViewportSize({width:390,height:844});await page.screenshot({path:'docs/closeflow-mobile.png',fullPage:true});assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true);
 assert.deepEqual(errors,[]);
 const bad=await page.request.get(base+'/api/periods/2026-13');assert.equal(bad.status(),400);
 console.log('PASS: browser failure, checkpoint persistence, retry, exact report, one notification, CSV export, period isolation, mobile layout, invalid period, no JS errors.');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
