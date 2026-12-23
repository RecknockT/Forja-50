// node tests/chat-history.cjs <opencode.exe>  (requires jsdom)
const {JSDOM}=require("jsdom");
const assert=require("node:assert/strict");
const {createServer}=require("node:http");
const {spawn}=require("node:child_process");
const {randomUUID}=require("node:crypto");
const {readFileSync,mkdtempSync,mkdirSync}=require("node:fs");
const {join,resolve}=require("node:path");
const {tmpdir}=require("node:os");
const pause=ms=>new Promise(resolve=>setTimeout(resolve,ms));
async function wait(check){
  for(let i=0;i<150;i++){if(await check())return;await pause(100);}
  throw Error("Timeout: "+check);
}
async function listen(server){
  await new Promise(ok=>server.listen(0,"127.0.0.1",ok));
  return server.address().port;
}
async function main(){
  const dir=mkdtempSync(join(tmpdir(),"forja-chat-"));
  const project=join(dir,"project");mkdirSync(project);
  const provider=createServer(async(req,res)=>{
    for await(const _ of req){}
    res.writeHead(200,{"Content-Type":"text/event-stream"});
    const send=(delta,finish_reason=null)=>res.write("data: "+JSON.stringify({
      id:"test",object:"chat.completion.chunk",model:"fixture",created:Math.floor(Date.now()/1000),
      choices:[{index:0,delta,finish_reason}]
    })+"\n\n");
    send({role:"assistant"});send({content:"Respuesta de prueba"});send({},"stop");res.end("data: [DONE]\n\n");
  });
  const modelPort=await listen(provider);
  const socket=createServer(),port=await listen(socket);
  await new Promise(ok=>socket.close(ok));
  const password=randomUUID(),base="http://127.0.0.1:"+port;
  const config={model:"local/fixture",small_model:"local/fixture",enabled_providers:["local"],autoupdate:false,share:"disabled",
    providers:{local:{name:"Local",env:["FORJA_LOCAL_API_KEY"],package:"@opencode/ai/providers/openai-compatible",
      settings:{baseURL:"http://127.0.0.1:"+modelPort+"/v1"},models:{fixture:{name:"Fixture",modelID:"fixture",capabilities:{tools:true},limit:{context:131072,output:8000}}}}}};
  const env={...process.env,OPENCODE_PASSWORD:password,OPENCODE_CONFIG_CONTENT:JSON.stringify(config),
    OPENCODE_DISABLE_AUTOUPDATE:"true",OPENCODE_DISABLE_DEFAULT_PLUGINS:"true",DO_NOT_TRACK:"1",FORJA_LOCAL_API_KEY:"test"};
  for(const type of ["CONFIG","CACHE","DATA","STATE"])env["XDG_"+type+"_HOME"]=join(dir,type);
  const child=spawn(resolve(process.argv[2]),["serve","--hostname","127.0.0.1","--port",String(port)],{cwd:project,env,windowsHide:true,stdio:"ignore"});
  let page;
  try{
    const call=(path,options={})=>fetch(base+path,{...options,headers:{"Content-Type":"application/json",Authorization:"Basic "+Buffer.from("opencode:"+password).toString("base64")}});
    const api=async(path,data)=>{
      const r=await call("/api/session"+path,data?{method:"POST",body:JSON.stringify(data)}:{});
      if(!r.ok)throw Error(await r.text());
      return (await r.json()).data;
    };
    await wait(()=>call("/api/info").then(r=>r.ok,()=>false));
    const {id}=await api("",{title:"Prueba",location:{directory:project}});
    const log=async(s=id)=>api("/"+s+"/message?order=desc&limit=50");
    const users=async(s=id)=>(await log(s)).filter(m=>m.type==="user").reverse().map(m=>m.text);
    for(const text of ["Uno","Dos"]){
      await api("/"+id+"/prompt",{text,files:[{name:"a.txt",uri:"data:text/plain;base64,SG9sYQ=="}]});
      await wait(async()=>{const m=await log();return m[0]?.type==="idle"&&m.find(x=>x.type==="user")?.text===text;});
    }
    const source=file=>readFileSync(join(__dirname,"../src/MiIALocal.Desktop/Workspace/Chat."+file),"utf8");
    page=new JSDOM(source("html"),{url:base+"/?session="+id,runScripts:"outside-only"});
    const w=page.window,doc=w.document;
    w.HTMLElement.prototype.scrollIntoView=()=>{};
    w.AbortSignal=AbortSignal;
    let listener,opened,backup,reject=false;
    w.chrome={webview:{addEventListener:(_,cb)=>listener=cb,postMessage:msg=>{
      if(msg.action==="ready")listener({data:{type:"ready",sid:id,rules:""}});
      if(msg.action==="open")opened=msg.value;
    }}};
    w.fetch=async(path,opts)=>{
      if(reject&&path.endsWith("/prompt"))return Response.json({message:"Fallo simulado"},{status:400});
      const r=await call(path,opts);
      if(path.endsWith("/fork")&&opts.body==="{}")backup=(await r.clone().json()).data.id;
      if(!r.ok)console.error(path,r.status,(await r.clone().text()).slice(0,180));
      return r;
    };
    w.eval('const cfg={engine:"Qwen4",limit:131072,fontSize:14,permission:0,vision:true};\n'+source("js")+'\nwindow.elapsed=responseTime;');
    assert.equal(w.elapsed({time:{created:1000}},[{time:{created:2000,completed:3000}},{time:{created:58000,completed:66000}}]),"1 min 5 s");
    assert.equal(w.elapsed({time:{created:1000}},[{time:{created:2000}}]),"");
    const buttons=label=>[...doc.querySelectorAll("button")].filter(x=>x.textContent===label);
    await wait(()=>buttons("Editar").length===2);
    assert.equal(doc.querySelectorAll(".responseTime").length,2);
    assert.equal(buttons("Reintentar en otro chat").length,0);
    await buttons("Bifurcar en chat nuevo")[0].onclick();
    assert.ok(opened,doc.querySelector("#notice").textContent);
    assert.deepEqual(await users(opened),["Uno"]);
    assert.ok((await log(opened)).some(m=>m.finish==="stop"));
    const firstBranch=opened;opened=null;
    await buttons("Bifurcar en chat nuevo")[1].onclick();
    assert.deepEqual(await users(opened),["Uno","Dos"]);
    await buttons("Editar")[0].onclick();
    await buttons("Cancelar")[0].onclick();
    assert.deepEqual(await users(),["Uno","Dos"]);
    await buttons("Editar")[0].onclick();
    const input=doc.querySelector(".editMessage textarea");
    assert.equal(input.value,"Uno");
    input.value="Corregido";input.oninput();
    reject=true;
    await buttons("Guardar y enviar")[0].onclick();
    assert.ok(doc.querySelector(".editMessage .bad").textContent.includes("Fallo simulado"),doc.querySelector(".editMessage .bad").textContent);
    assert.ok(!(await api("/"+id)).revert);
    assert.deepEqual(await users(),["Uno","Dos"]);
    reject=false;
    await buttons("Guardar y enviar")[0].onclick();
    assert.ok(!doc.querySelector(".editMessage"),doc.querySelector(".editMessage .bad")?.textContent);
    await wait(async()=>{const m=await log();return m[0]?.type==="idle"&&m.find(x=>x.type==="user")?.text==="Corregido";});
    assert.deepEqual(await users(),["Corregido"]);
    assert.equal((await log()).find(m=>m.type==="user").files[0].data,"SG9sYQ==");
    assert.deepEqual(await users(backup),["Uno","Dos"]);
    assert.match((await api("/"+backup)).title,/^Antes de editar/);
    assert.ok((await api("?limit=200")).some(item=>item.id===backup&&!item.parentID));
    assert.deepEqual(await users(firstBranch),["Uno"]);
    await wait(()=>buttons("Editar").length===1&&doc.querySelector(".responseTime"));
    assert.equal(doc.querySelector("article.user .user").firstChild.textContent,"Corregido");
    console.log("PASS tiempos, bifurcaciones, edición, cancelación, fallo, adjuntos e historial");
  }finally{
    page?.window.close();child.kill();provider.closeAllConnections();provider.close();
  }
}
main().catch(e=>{console.error(e);process.exitCode=1;});
