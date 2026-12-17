// node tests/test-lease.cjs in a copy with no live tray. No login or input.
const { spawn } = require('node:child_process');
const { createInterface } = require('node:readline');
const { once } = require('node:events');
const assert = require('node:assert/strict');
const { setTimeout: wait } = require('node:timers/promises');
const path = require('node:path');
const bin=path.resolve(__dirname,'../bin');
const start=(name,arg)=>spawn(path.join(bin,name),[arg],{windowsHide:true,stdio:['pipe','pipe','inherit']});
const children=[];
async function client(){
  const p=start('LocalRdpMcp.exe','--stdio');
  children.push(p);
  const responses=createInterface({input:p.stdout})[Symbol.asyncIterator]();
  let id=0;
  async function rpc(method,params){
    p.stdin.write(JSON.stringify({jsonrpc:'2.0',method,params,id:++id})+'\n');
    const next=await responses.next();
    const r=JSON.parse(next.value);
    assert.equal(r.id,id);
    if(r.error)throw Error(r.error.message);
    return r.result;
  }
  await rpc('initialize',{protocolVersion:'2025-11-25',clientInfo:{name:'lease-test',version:'1'},capabilities:{}});
  p.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n');
  const call=async(name,args={})=>{
    const r=await rpc('tools/call',{name,arguments:args});
    if(r.isError)throw Error(r.content[0].text);
    return JSON.parse(r.content[0].text);
  };
  return {p,acquire:(args)=>call('desktop_acquire',args),release:()=>call('desktop_release'),status:()=>call('desktop_status')};
}
(async()=>{
  let probe;
  try{
    const a=await client(),b=await client(),c=await client();
    assert.equal((await a.status()).state,'offline','Use a separate installation directory without a running tray.');
    probe=start('LocalRdpDesk.exe','--check');
    let state;
    for(let i=0;i<30;i++){await wait(150);state=await a.status();if(state.state==='diagnostic')break;}
    assert.equal(state.state,'diagnostic');
    assert.equal(state.brokerPid,probe.pid);
    assert.equal((await a.acquire()).granted,true);
    assert.equal((await b.acquire()).position,1);
    assert.equal((await c.acquire()).position,2);
    assert.equal((await c.release()).released,false);
    assert.equal((await c.acquire()).position,2);
    assert.equal((await c.status()).lease.ownerPid,a.p.pid);
    const pending=b.acquire({waitMs:4000});
    await wait(400);
    assert.equal((await a.release()).released,true);
    assert.equal((await a.acquire()).granted,false);
    assert.equal((await pending).granted,true);
    assert.equal((await c.status()).lease.position,1);
    console.log('PASS FIFO, cancellation, non-owner release, bounded wait and handoff');
    const stopped=once(b.p,'exit'); b.p.kill(); await stopped;
    assert.equal((await c.acquire({ttlSeconds:10})).granted,true);
    assert.equal((await a.status()).lease.ownerPid,c.p.pid);
    await wait(10300);
    assert.equal((await a.acquire()).granted,true);
    assert.equal((await c.status()).lease.ownerPid,a.p.pid);
    assert.equal((await a.release()).released,true);
    assert.equal((await c.status()).lease.busy,false);
    console.log('PASS process exit recovery, idle timeout and clean release');
  } finally {
    for(const p of children)if(p.exitCode===null)p.stdin.end();
    if(probe && probe.exitCode===null)probe.kill(); // Only our no-login diagnostic process.
  }
})().catch(e=>{console.error(e);process.exitCode=1});
