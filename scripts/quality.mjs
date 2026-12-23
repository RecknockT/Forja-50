import { randomInt } from 'node:crypto'
import { parseArgs } from 'node:util'
import assert from 'node:assert/strict'

const { values } = parseArgs({ options: {
  port: { type: 'string' }, model: { type: 'string' },
  rows: { type: 'string', default: '3000' }, selftest: { type: 'boolean' }
} })
const rows = Number(values.rows)
assert(Number.isInteger(rows) && rows >= 100 && rows <= 8000)
const port = Number(values.port)
if (!values.selftest) {
  assert(Number.isInteger(port) && port > 0 && port < 65536, 'Falta --port')
  assert(values.model && process.env.FORJA_TEST_KEY, 'Falta --model o FORJA_TEST_KEY')
}

// Never evaluate generated code. Only accept an exact edit to a fixed fixture.
const cases = [
  ['programación', 'En JS, function ultimo(a){return a[a.length]} devuelve undefined para [1,2]. Reemplazá solo el índice para devolver el último valor. Respondé solo con la expresión del índice.', 'a.length-1'],
  ['programación', 'En Python, def pares(xs): return [x for x in xs if x % 2] devuelve impares. Conservá el orden y los duplicados. Respondé solo con el resultado de la función corregida para [4,3,0,-2,4].', '[4,0,-2,4]'],
  ['razonamiento', 'Un lote tiene 480 piezas. Se aparta un sexto y después se descartan 8 de las restantes. Respondé solo con la cantidad final.', '392'],
  ['razonamiento', 'A tarda 7 minutos. Cuando termina arrancan B y C en paralelo, duran 5 y 9. D empieza al terminar ambas y tarda 3. Respondé solo con la duración total en minutos.', '19']
]
const keys = Array.from({length: 3}, () => randomInt(100000, 1000000))
const lines = Array.from({length: rows}, (_, i) => 'Registro ' + i + ' operativo')
for (const [i, pos] of [1, Math.floor(rows/2), rows-2].entries()) lines[pos] = 'Clave ' + keys[i]
cases.push(['contexto', lines.join('\n') + '\nDevolvé las tres claves en orden de aparición, solo números separados por comas.', keys.join(',')])

const tool = { type: 'function', function: { name: 'inventario', description: 'Consulta existencias por lote',
  parameters: {type:'object', properties:{lote:{type:'integer'}}, required:['lote'], additionalProperties:false} } }
const request = async (messages, tools) => {
  const response = await fetch('http://127.0.0.1:' + port + '/v1/chat/completions', {
    method: 'POST', redirect: 'error', signal: AbortSignal.timeout(300000),
    headers: { Authorization: 'Bearer ' + process.env.FORJA_TEST_KEY, 'Content-Type':'application/json' },
    body: JSON.stringify({ model:values.model, messages, tools, temperature:0, max_tokens:3072, stream:false })
  })
  if (!response.ok) throw Error('HTTP ' + response.status)
  return response.json()
}
function validCall(message) {
  const calls = message.tool_calls
  if (calls?.length !== 1 || !calls[0].id || calls[0].function?.name !== 'inventario') return false
  try { return JSON.stringify(JSON.parse(calls[0].function.arguments)) === '{"lote":73}' }
  catch { return false }
}
function matches(content, expected) {
  return typeof content === 'string' && content.trim().replace(/ *([,\[\]-]) */g, '$1') === expected
}
if (values.selftest) {
  for (const [, , expected] of cases) {
    assert(matches(expected, expected))
    assert(!matches(expected + '0', expected))
  }
  assert(!matches('3 92', '392'))
  assert(matches('[4, 0, -2, 4]', cases[1][2]))
  const call = { id:'1', function:{ name:'inventario', arguments:'{"lote":73}' } }
  assert(validCall({tool_calls:[call]}))
  assert(!validCall({tool_calls:[call, call]}))
  assert(!validCall({tool_calls:[{...call, function:{name:'inventario', arguments:'{"lote":74}'}}]}))
  console.log('PASS validadores locales sin inferencia')
} else {
  async function run(category, prompt, expected, tools) {
    const start = performance.now()
    const messages = [{role:'user',content:prompt}]
    let passed = false, tokens = null, error
    try {
      const first = await request(messages, tools)
      tokens = first.usage?.prompt_tokens ?? null
      const message = first.choices[0].message
      if (!tools) passed = matches(message.content, expected)
      else if (validCall(message)) {
        const stock = randomInt(100,1000)
        messages.push(message, {role:'tool',tool_call_id:message.tool_calls[0].id,content:JSON.stringify({stock})})
        const last = (await request(messages, tools)).choices[0].message
        passed = !last.tool_calls?.length && matches(last.content, String(stock - 7))
      }
    } catch (e) { error = e.message }
    console.log(JSON.stringify({category, model:values.model, passed, tokens, ms:Math.round(performance.now()-start), error}))
    if (!passed) process.exitCode = 1
  }
  for (const entry of cases) await run(...entry)
  await run('herramientas', 'Consultá inventario una vez para el lote 73. Restá 7 al stock devuelto. Respondé solo el número final.', null, [tool])
}
