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
    const prompt=async text=>{
      await api("/"+id+"/prompt",{text,files:[{name:"a.txt",uri:"data:text/plain;base64,SG9sYQ=="}]});
      await wait(async()=>{const m=await log();return m[0]?.type==="idle"&&m.find(x=>x.type==="user")?.text===text;});
    };
    await prompt("Uno");await prompt("Dos anterior");
    const legacy=(await api("/"+id+"/fork",{})).id;
    await call("/api/session/"+legacy,{method:"PATCH",body:JSON.stringify({title:"Antes de editar · Prueba"})});
    await api("/"+id+"/revert/stage",{messageID:(await log()).find(m=>m.type==="user").id,files:false});
    await prompt("Dos");
    const source=file=>readFileSync(join(__dirname,"../src/MiIALocal.Desktop/Workspace/Chat."+file),"utf8");
    page=new JSDOM(source("html"),{url:base+"/?session="+id,runScripts:"outside-only"});
    const w=page.window,doc=w.document;
    w.HTMLElement.prototype.scrollIntoView=()=>{};
    w.AbortSignal=AbortSignal;
    let listener,opened,reject=false;
    const versions=new Map(),measurements=[],snapshots=new Map();
    w.chrome={webview:{addEventListener:(_,cb)=>listener=cb,postMessage:msg=>{
      if(msg.action==="ready")listener({data:{type:"ready",sid:id,rules:""}});
      if(msg.action==="open")opened=msg.value;
      if(msg.action==="captureEdits"||msg.action==="checkEdits"){
        const {turn,requestId,files}=msg.value;
        if(files)snapshots.set(turn,files);
        listener({data:{sid:id,type:"audit",requestId,result:files?true:{
          Changed:[],Unchanged:snapshots.get(turn),Unknown:[]
        }}});
      }
      if(["diagnostics","memory"].includes(msg.action)){
        measurements.push(msg.action);
        listener({data:{sid:id,type:"memory",requestId:msg.value,reading:"Lectura local"}});
      }
      if(["saveVersion","readVersion"].includes(msg.action)){
        const {messages,key,requestId}=msg.value;
        const hash=String(versions.size+1).padStart(64,"0");
        if(messages)versions.set(hash,structuredClone(messages));
        listener({data:{sid:id,type:"version",requestId,result:messages?hash:versions.get(key)}});
      }
    }}};
    w.fetch=async(path,opts)=>{
      if(reject&&path.endsWith("/prompt"))return Response.json({message:"Fallo simulado"},{status:400});
      const r=await call(path,opts);
      if(!r.ok)console.error(path,r.status,(await r.clone().text()).slice(0,180));
      return r;
    };
    w.eval('const cfg={engine:"Qwen4",limit:131072,fontSize:14,permission:0,vision:true};\n'+source("js")+'\nObject.assign(window,{elapsed:responseTime,timingDetails,addContext,userText,showEvidence});');
    const task={text:"En ajedrez/js/engine.js implementá la función y agregá pruebas en ajedrez/pruebas.js."};
    await w.addContext(task);
    const build={text:"Editá config.json y perfil.json. Ejecutá node --test control.cjs"};
    await w.addContext(build);
    assert.deepEqual([...snapshots.get(build.metadata.forjaAudit)],["config.json","perfil.json"]);
    const article=doc.createElement("article");
    w.showEvidence(article,task,[],{id:"missing"},"Implementé los cambios en los dos archivos permitidos.");
    await wait(()=>article.querySelector(".editEvidence.bad"));
    assert.match(article.textContent,/Sin cambios en disco · ajedrez\/js\/engine.js, ajedrez\/pruebas.js/);
    const pc={text:"procesos o servicios que podriamos cerrar o optimizar de la pc"};
    const original=pc.text;
    await w.addContext(pc);
    assert.equal(w.userText(pc),original);
    assert.ok(pc.text.includes("Lectura local"));
    await w.addContext({text:"revisalo otra vez"},pc);
    await w.addContext({text:"RAM y VRAM"});
    await w.addContext({text:"implementá servicios de facturación"});
    await w.addContext({text:"¿Cómo funciona un procesador?"});
    assert.deepEqual(measurements,["diagnostics","diagnostics","memory"]);
    const step={time:{created:0,firstToken:1000,streamed:5000,completed:5000},tokens:{cache:{read:123}},content:[
      {type:"reasoning",time:{created:1000,completed:2000}},{type:"text"},
      {type:"tool",time:{ran:2000,completed:3500}},{type:"tool",time:{ran:3000,completed:4000}}]};
    assert.match(w.timingDetails(pc,[step]),/Razonamiento 1,0 s · Herramientas 2,0 s · Generación 1,0 s · Caché 123/);
    assert.equal(w.elapsed({time:{created:0},metadata:{forjaMeasurementMs:800}},[step]),"6 s");
    assert.equal(w.elapsed({time:{created:1000}},[{time:{created:2000,completed:3000}},{time:{created:58000,completed:66000}}]),"1 min 5 s");
    assert.equal(w.elapsed({time:{created:1000}},[{time:{created:2000}}]),"");
    const buttons=label=>[...doc.querySelectorAll("button")].filter(x=>x.textContent===label);
    await wait(()=>buttons("Editar").length===2);
    assert.equal(doc.querySelector(".versions span")?.textContent,"2/2",doc.querySelector("#notice").textContent);
    assert.ok((await api("/"+legacy)).time.archived);
    await buttons("‹")[0].onclick();
    assert.equal(doc.querySelectorAll("article.user .user")[1].firstChild.textContent,"Dos anterior");
    await buttons("›")[0].onclick();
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
    assert.equal((await api("?archived=false&limit=200")).length,3);
    assert.deepEqual(await users(firstBranch),["Uno"]);
    await wait(()=>buttons("Editar").length===1&&doc.querySelector(".responseTime")&&doc.querySelector("#stop").hidden);
    assert.equal(doc.querySelector("article.user .user").firstChild.textContent,"Corregido");
    const counter=()=>doc.querySelector(".versions span")?.textContent;
    assert.equal(counter(),"2/2");
    await buttons("‹")[0].onclick();
    assert.equal(counter(),"1/2",doc.querySelector("#notice").textContent);
    assert.equal(doc.querySelectorAll("article.user").length,2);
    assert.equal(doc.querySelector("article.user .user").firstChild.textContent,"Uno");
    assert.equal(doc.querySelector("#composer").hidden,true);
    await buttons("›")[0].onclick();
    assert.equal(counter(),"2/2");
    await buttons("Editar")[0].onclick();
    const second=doc.querySelector(".editMessage textarea");
    second.value="Tercero";second.oninput();
    await buttons("Guardar y enviar")[0].onclick();
    await wait(()=>counter()==="3/3"&&doc.querySelector(".responseTime")&&doc.querySelector("#stop").hidden);
    await buttons("‹")[0].onclick();
    assert.equal(counter(),"2/3");
    assert.equal(doc.querySelector("article.user .user").firstChild.textContent,"Corregido");
    await buttons("‹")[0].onclick();
    assert.equal(counter(),"1/3");
    doc.querySelector("#currentVersion").click();
    assert.equal(counter(),"3/3");
    assert.deepEqual(await users(),["Tercero"]);
    assert.equal((await api("?limit=200")).length,4);
    const reader=new JSDOM(source("html"),{url:base+"/?session="+id,runScripts:"outside-only"});
    try{
      const rw=reader.window,rd=rw.document,reads=[];
      rw.AbortSignal=AbortSignal;
      rw.HTMLElement.prototype.scrollIntoView=()=>{};
      rw.fetch=(path,opts)=>{reads.push([path,opts.method]);return call(path,opts);};
      rw.eval('const cfg={browsing:true,engine:"Qwen4",limit:131072,fontSize:14};\n'+source("js")+'\nObject.assign(window,{generationRate,render});');
      await wait(()=>rd.querySelector(".responseTime"));
      assert.ok(rd.querySelector("#composer").hidden);
      assert.match(rd.querySelector("#progress").textContent,/IA apagada/);
      assert.equal(rd.querySelector(".versions span").textContent,"3/3");
      assert.equal(rd.querySelector("article.user .user").firstChild.textContent,"Tercero");
      assert.equal(reads.length,2);
      assert.ok(reads.every(([path,method])=>method==="GET"&&path.startsWith("/api/session/"+id)));
      assert.ok(!rd.body.textContent.includes("Guardar y enviar"));
      const reply={id:"final",type:"assistant",finish:"stop",content:[{type:"text",text:"Listo"}],
        time:{created:1000,firstToken:5000,streamed:7000,completed:7500},tokens:{output:350,reasoning:100,cache:{read:2000}}};
      rw.render([reply]);
      assert.match(rd.querySelector(".responseTime").textContent,/225,0 tokens\/s/);
      assert.equal(rw.generationRate({...reply,time:{firstToken:5000,completed:7000},tokens:{output:350}}).label,"175,0 tokens/s");
      for(const time of [{completed:7000},{firstToken:7000,completed:7000},{firstToken:8000,completed:7000}])
        assert.equal(rw.generationRate({...reply,time}),null);
      assert.equal(rw.generationRate({...reply,tokens:{}}),null);
    }finally{reader.window.close();}
    console.log("PASS tiempos, bifurcaciones, edición, cancelación, fallo, adjuntos e historial");
  }finally{
    page?.window.close();child.kill();provider.closeAllConnections();provider.close();
  }
}
main().catch(e=>{console.error(e);process.exitCode=1;});
