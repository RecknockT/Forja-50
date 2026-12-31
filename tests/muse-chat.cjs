// Ejecutar solo después de revisar el diff de la copia candidata.
const fs = require("node:fs");
const vm = require("node:vm");
const [file, id] = process.argv.slice(2);
const source = fs.readFileSync(file, "utf8");
new vm.Script(source);
const name = id === "historial" ? "versionKeys" : "generationRate";
const start = source.indexOf("function " + name + "(");
const end = source.indexOf("\n}", start);
if (start < 0 || end < 0) throw Error("Función ausente");
const context = vm.createContext({sid: "test"}, {codeGeneration:{strings:false, wasm:false}});
const run = code => vm.runInContext(code, context, {timeout:1000});
run(source.slice(start, end + 2));
const failures = [];
let checks = 0;
function check(label, input, expected, legacy = {}) {
  checks++;
  const before = JSON.stringify([input, legacy]);
  context.msg = input;
  context.session = {metadata:{forjaLegacy: legacy}};
  const value = run(name + "(msg)");
  let valid = JSON.stringify([input,legacy]) === before;
  if (id === "historial" || expected === null) valid &&= JSON.stringify(value) === JSON.stringify(expected);
  else valid &&= value?.label === expected[0] && value.seconds === expected[1] &&
      value.description.includes(input.tokens.output+" tokens de salida + "+(input.tokens.reasoning??0)+" de razonamiento");
  if (!valid) failures.push(label);
}
if (id === "historial") {
  const a = "ab".repeat(32), b = "C4".repeat(32), A = a.toUpperCase();
  const row = (keys, session="test") => ({id:"m",metadata:{forjaVersions:{keys,session}}});
  check("orden",row([b,a,A,b.toLowerCase(),a]),[b,A]);
  check("invalidos",row([a+" ",a+"\n",a.slice(1),"x".repeat(64),null,2,[a],{},a]),[A]);
  check("legacy",row([b],"otra"),[A],{m:[a,A]});
  check("sin metadata",{id:"m"},[b],{m:[b]});
  check("sesion vacia",row([]),[],{m:[b]});
  check("no array",row(a),[]);
} else {
  const rate = (output,reasoning,streamed=2500,completed=4500,firstToken=500) =>
    ({tokens:{output,reasoning},time:{streamed,completed,firstToken}});
  check("razonamiento",rate(0,5),["2,0 tokens/s",2]);
  check("sin razonamiento",rate(5,undefined),["2,0 tokens/s",2]);
  check("prioridad",rate(2,2),["1,5 tokens/s",2]);
  for(const end of [NaN,Infinity,500,300])check("fallback "+end,rate(4,2,end),["1,3 tokens/s",4]);
  for(const pair of [[1,0],[0,1],[-1,4],[4,-1],[2.5,3],[1,2.5],[2**53,0],[2,2**53],["2",2],[2,null]])
    check("contador "+JSON.stringify(pair),rate(...pair),null);
  check("ambos inválidos",rate(3,2,0,0),null);
  check("sin fecha",rate(3,2,0,0,NaN),null);
}
console.log(JSON.stringify({checks,failures}));
