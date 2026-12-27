const $=id=>document.getElementById(id), steps=['Validate ledger','Reconcile journals','Generate report','Notify stakeholders'];
let state, busy=false, clientError='';
const money=c=>new Intl.NumberFormat('en-US',{style:'currency',currency:'USD'}).format(c/100);
const label=s=>({NotStarted:'Not started',Running:'In progress',Failed:'Paused · failed',Completed:'Completed'}[s]||s);
function node(tag,content,cls){let n=document.createElement(tag);n.textContent=content??'';if(cls)n.className=cls;return n;}
async function request(action='',body){
 const period=$('period').value;
 if(!period)throw Error('Select an accounting period.');
 const r=await fetch('/api/periods/'+encodeURIComponent(period)+(action?'/'+action:''),action?{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body??{})}:{});
 if(!r.ok)throw Error('Request failed: '+r.status);
 const data=await r.json();if(data.period=== $('period').value){state=data;render();}
}
function render(){
 if(!state)return;
 $('periodTitle').textContent=state.period;$('status').className='status '+state.status.toLowerCase();$('status').textContent=label(state.status);
 $('progress').style.width=state.completedSteps*25+'%';
 $('steps').replaceChildren(...steps.map((step,i)=>{
 const done=i<state.completedSteps, current=i===state.completedSteps&&state.status==='Running';
 const el=node('div','', 'step '+(done?'done':current?'current':''));el.append(node('span',done?'✓':i+1,'dot'),node('b',step),node('small',done?'Committed':current?'Ready':state.status==='Failed'&&i===state.completedSteps?'Failed · retry available':'Pending'));return el;}));
 $('error').textContent=clientError||state.error||'';
 $('attempt').textContent=state.attempts+' attempt'+(state.attempts===1?'':'s')+' · '+state.completedSteps+'/4 checkpoints committed · persisted in SQLite';
 $('start').disabled=busy||state.status!=='NotStarted';$('failure').disabled=busy||state.status!=='NotStarted';$('advance').disabled=busy||state.status!=='Running';$('runall').disabled=busy||state.status!=='Running';$('retry').disabled=busy||state.status!=='Failed';$('period').disabled=busy;
 $('ledger').replaceChildren(...state.ledger.map(r=>{let row=node('tr');row.append(node('td',r.journal),node('td',r.account),node('td',r.debitCents?money(r.debitCents):'—'),node('td',r.creditCents?money(r.creditCents):'—'));return row;}));
 const report=state.report;
 $('revenue').textContent=report?money(report.revenueCents):'—';$('expense').textContent=report?money(report.expenseCents):'—';$('income').textContent=report?money(report.netIncomeCents):'—';$('balance').textContent=report?(report.totalDebitsCents===report.totalCreditsCents?'Balanced':'Review'):'—';$('journalCount').textContent=report?report.journalCount+' journals reconciled':'Waiting for report';$('download').disabled=!report;
 $('audit').replaceChildren(...(state.audit.length?state.audit.slice().reverse().map(a=>{let e=node('div','','event');e.append(node('b',a.action),node('small',new Date(a.at).toLocaleTimeString()+' · '+a.detail));return e;}):[node('p','No events yet. Start the close to begin the audit trail.')]));
 $('notifications').replaceChildren(...(state.notifications.length?state.notifications.map(n=>{let div=node('div','','notification');div.append(node('b',n.subject),node('small',n.recipient+' · '+n.status),node('small','Outbox record: '+n.key));return div;}):[node('p','No outbox records yet. Notifications are simulated; no external messages are sent.')]));
}
async function action(doit){if(busy)return;busy=true;clientError='';render();try{await doit();}catch(e){clientError=e.message;$('error').textContent=clientError;}finally{busy=false;render();}}
$('start').onclick=()=>action(()=>request('start',{simulateFailure:$('failure').checked}));
$('advance').onclick=()=>action(()=>request('advance'));
$('runall').onclick=()=>action(async()=>{for(let i=0;i<4&&state.status==='Running';i++)await request('advance');});
$('retry').onclick=()=>action(()=>request('retry'));
$('period').onchange=()=>action(()=>request());
$('download').onclick=()=>{let r=state.report;if(!r)return;let rows=[['Period','Revenue USD','Expense USD','Net income USD','Debits USD','Credits USD','Journals','Data'],[state.period,r.revenueCents/100,r.expenseCents/100,r.netIncomeCents/100,r.totalDebitsCents/100,r.totalCreditsCents/100,r.journalCount,'Synthetic']];let url=URL.createObjectURL(new Blob([rows.map(x=>x.join(',')).join('\n')],{type:'text/csv'}));let a=document.createElement('a');a.href=url;a.download='closeflow-'+state.period+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000);};
action(()=>request());
