const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const test = require("node:test");
const chat = fs.readFileSync(require.resolve("../src/MiIALocal.Desktop/Workspace/Chat.js"), "utf8");
const source = chat.slice(chat.indexOf("async function addFiles("),chat.indexOf("function exportChat("));

async function attach(files, enabled=true, vision=true) {
  const events=[];
  const context={
    cfg:{prepareVision:enabled,vision,pdf:false},attached:[],
    host:(...args)=>events.push(args),notice:()=>{},renderFiles:()=>{},
    FileReader:class {
      readAsDataURL(file) {
        events.push(file.name);
        this.result="data:"+file.type+";base64,AA==";
        this.onload();
      }
    }
  };
  vm.runInNewContext(source,context);
  await context.addFiles(files);
  return events;
}
const png={type:"image/png",name:"a.png",size:20};
test("La ayuda de transcripción solo se agrega con imágenes de Glimmer",async()=>{
  for(const [enabled,mime,added] of [[true,"image/png",true],[false,"image/jpeg",false],[true,"text/plain",false]]){
    const context={cfg:{prepareVision:enabled},projectRules:""};
    vm.runInNewContext(chat.slice(chat.indexOf("async function addContext("),chat.indexOf("function measurementMs(")),context);
    const payload={text:"Leé la etiqueta",files:[{uri:"data:"+mime+";base64,AA=="}]};
    const original=payload.text;
    await context.addContext(payload);
    assert.equal(payload.text.includes("Lectura visual"),added);
    if(added)assert.equal(payload.metadata.forjaTextLength,original.length);
    else assert.equal(payload.text,original);
  }
});
test("Una señal sin contenido antes de leer la primera imagen del lote",async()=>{
  assert.deepEqual(await attach([png,png,png]),[["prepareVision"],"a.png","a.png","a.png"]);
});
test("No se anticipa el codificador para otros perfiles, PDF, texto o adjuntos rechazados",async()=>{
  assert.deepEqual(await attach([png],false),["a.png"]);
  assert.deepEqual(await attach([png],true,false),[]);
  assert.deepEqual(await attach([{...png,size:11*1024*1024}]),[]);
  assert.deepEqual(await attach([{...png,type:"application/pdf",name:"a.pdf"}]),[]);
  assert.deepEqual(await attach([{...png,type:"text/plain",name:"a.txt"}]),["a.txt"]);
});
