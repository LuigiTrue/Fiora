import assert from 'node:assert/strict'
import test from 'node:test'
import { decode, invoiceFiles, supplierName } from '../src/features/capture/documents.ts'
import { matchingFolders, saveAttestation } from '../src/features/capture/storage.ts'

const files = decode({ pdf: 'JVBERi0=', xml: '77u/PE5GZS8+' })
const key = '1'.repeat(44)

test('normaliza o fornecedor sem permitir caminhos, nomes reservados ou espaços finais', () => {
  assert.equal(supplierName('  São<>:/"\\|?*   José... '), 'SÃO JOSÉ')
  assert.equal(supplierName('...'), '')
  assert.equal(supplierName('con.abc'), '_CON.ABC')
  assert.equal(supplierName('A'.repeat(500)).length, 60)
})

function directory() {
  const entries = new Map()
  function get(name, options, make) {
    if (!entries.has(name)) {
      if (!options?.create) throw new DOMException('Ausente', 'NotFoundError')
      entries.set(name, make())
    }
    return entries.get(name)
  }
  return {
    async *values() {
      for (const [name, handle] of entries) yield { name, kind: handle.getFile ? 'file' : 'directory', ...handle }
    },
    getDirectoryHandle: (name, options) => get(name, options, directory),
    getFileHandle: (name, options) => get(name, options, () => {
      let data = new Blob([])
      return {
        writes: 0,
        getFile: () => data,
        createWritable() {
          this.writes++
          let next
          return {
            write: bytes => { next = new Blob([bytes]) },
            close: () => { data = next },
            abort: async () => {},
          }
        },
      }
    }),
  }
}

test('lista apenas subpastas com o número completo, inclusive com zeros iniciais', async () => {
  const root = directory()
  for (const name of ['HOSPMED 1234','BEE 1234','NF-001234 paga','BEE 12345','A 51234'])
    root.getDirectoryHandle(name, { create: true })
  root.getFileHandle('1234.pdf', { create: true })
  assert.deepEqual(await matchingFolders(root, 1234, new AbortController().signal),
    ['BEE 1234','HOSPMED 1234','NF-001234 paga'])
})

test('grava apenas o PDF atestado e o XML, preservando o nome mesmo em outra pasta', async () => {
  const dir = directory().getDirectoryHandle('HOSPMED 1234', { create: true })
  const signal = new AbortController().signal
  const save = data => saveAttestation(dir, 'BEE 1234', key, { ...files, pdf: new Uint8Array(data) }, signal)
  await save([1,2])
  await save([1,2])
  const stamped = dir.getFileHandle('BEE 1234.pdf')
  globalThis.window = { confirm: () => false }
  try { await assert.rejects(save([3]), /não foi gravado/) }
  finally { delete globalThis.window }
  assert.equal(stamped.writes, 1)
  assert.equal(dir.getFileHandle('BEE 1234.xml').writes, 1)
  assert.deepEqual((await Array.fromAsync(dir.values())).map(e => e.name), ['BEE 1234.xml','BEE 1234.pdf'])
  assert.deepEqual([...new Uint8Array(await stamped.getFile().arrayBuffer())], [1,2])
})

test('decodifica todos os valores binários com ou sem suporte nativo a Base64', () => {
  const original = Uint8Array.from({ length: 65537 }, (_, i) => i % 256)
  const encoded = Buffer.from(original).toString('base64')
  const input = { pdf: encoded, xml: encoded }
  assert.deepEqual(decode(input).pdf, original)
  const descriptor = Object.getOwnPropertyDescriptor(Uint8Array, 'fromBase64')
  if (!descriptor) return
  try {
    Object.defineProperty(Uint8Array, 'fromBase64', { value: undefined })
    assert.deepEqual(decode(input).xml, original)
    assert.throws(() => decode({ ...input, pdf: '!!!' }))
  } finally { Object.defineProperty(Uint8Array, 'fromBase64', descriptor) }
})

test('o download usa um único PDF com os atestos e mantém o XML', async () => {
  const original = invoiceFiles('LOJA 10', files)
  assert.deepEqual(original.map(f => f.name), ['LOJA 10.pdf', 'LOJA 10.xml'])
  assert.deepEqual(original.map(f => f.type), ['application/pdf', 'application/xml'])
  assert.deepEqual(new Uint8Array(await original[0].arrayBuffer()), files.pdf)
  assert.deepEqual(new Uint8Array(await original[1].arrayBuffer()), files.xml)
  const processed = new Uint8Array([1, 2, 3])
  const stamped = invoiceFiles('LOJA 10', files, processed)
  assert.deepEqual(stamped.map(f => f.name), ['LOJA 10.pdf', 'LOJA 10.xml'])
  assert.deepEqual(new Uint8Array(await stamped[0].arrayBuffer()), processed)
})
