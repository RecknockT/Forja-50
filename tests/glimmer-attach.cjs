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
  if(enabled && vision && files.length===3)assert.equal(context.attached.length,1);
  return events;
}
const png={type:"image/png",name:"a.png",size:20};
const cropSource=chat.slice(chat.indexOf("function regionBounds("),chat.indexOf("async function visualRegions("));
test("El recorte auxiliar respeta cada píxel distinto, incluido el borde y el canal alfa",()=>{
  const context={};
  vm.runInNewContext(cropSource,context);
  const w=1952,h=1112,buf=new Uint32Array(w*h);
  assert.equal(context.regionBounds(buf,w,h),null);
  buf[452*w+871]=0xff000000;
  const center=context.regionBounds(buf,w,h);
  assert.deepEqual({...center},{x:591,y:312,width:560,height:280});
  buf.fill(0);
  buf[buf.length-1]=1;
  const corner=context.regionBounds(buf,w,h);
  assert.equal(corner.x+corner.width,w);
  assert.equal(corner.y+corner.height,h);
  buf[1]=2;
  assert.equal(context.regionBounds(buf,w,h),null);
});
test("Las regiones conservan el original y respetan límites, orientación y reenvíos",async()=>{
  for(const [w,h,enabled,request,large,expected] of [
    [3840,2160,true,"Leé los cuatro códigos después del signo igual en orden de lectura. Solo array JSON de cuatro cadenas.",false,5],
    [3840,2160,true,"Transcribí los cuatro valores de result en orden de lectura. Solo array JSON de cuatro cadenas.",false,5],
    [3840,2160,true,"Transcribí los cuatro valores de la columna CODIGO en orden de lectura. Solo array JSON de cuatro cadenas.",false,5],
    [3840,2160,true,"Transcribí la tabla",false,5],[3840,2160,true,"Leé el código sin recortes",false,1],
    [3840,2160,true,true,false,5],[2160,3840,true,true,false,5],
    [1920,1080,true,true,false,1],[3840,2160,false,true,false,1],
    [3840,2160,true,false,false,1],[3840,2160,true,true,true,1]
  ]){
    const draws=[],canvas={
      getContext:()=>({drawImage:(_,x,y)=>draws.push([x,y,canvas.width,canvas.height]),
        getImageData:()=>({data:new Uint8ClampedArray(canvas.width*canvas.height*4)})}),
      toDataURL:()=>"data:image/png;base64,"+"A".repeat(large?7000000:4)
    };
    const context={cfg:{prepareVision:enabled},projectRules:"",notice:()=>{},
      document:{createElement:()=>canvas},
      Image:class{naturalWidth=w;naturalHeight=h;async decode(){}}
    };
    vm.runInNewContext(chat.slice(chat.indexOf("function regionBounds("),chat.indexOf("function measurementMs(")),context);
    const original={name:"test.png",uri:"data:image/png;base64,AAAA"};
    const text=typeof request==="string"?request:request?"Leé por regiones":"Describí el paisaje";
    const payload={text,files:[original]};
    await context.addContext(payload);
    assert.equal(payload.files.length,expected);
    assert.equal(payload.files[0],original);
    assert.equal(payload.text.includes("solapamiento"),expected===5);
    if(expected===5){
      assert.deepEqual(draws[3],[32-w/2,32-h/2,w/2+32,h/2+32]);
      assert.equal(canvas.width,0);
      const count=draws.length;
      const retry={text,files:[original]};
      await context.addContext(retry);
      assert.equal(draws.length,count);
      assert.equal(retry.files.length,5);
      const edited={text,files:payload.files};
      await context.addContext(edited);
      assert.equal(edited.files.length,5);
      assert.equal(edited.text,payload.text);
    }
  }
});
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
