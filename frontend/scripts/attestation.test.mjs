import test from 'node:test'
import assert from 'node:assert/strict'
import { coordinates, fit, ids, position, preset, validate } from '../src/features/capture/attestation/layout.ts'

const pages = [{ width: 595, height: 842, rotation: 0 }, { width: 842, height: 595, rotation: 90 }]

test('cada disposição contém três campos válidos e áreas de assinatura internas', () => {
  for (const [i, page] of pages.entries()) for (const type of ['pair','stack','row']) {
    const fields = preset(type, i+1, page)
    assert.deepEqual(fields.map(f => f.id), ids)
    assert.equal(validate(fields, pages).size, 0)
    for (const field of fields) {
      const { signature: s, rotation, pageWidth, pageHeight } = coordinates(field, page)
      assert.deepEqual([rotation,pageWidth,pageHeight], [page.rotation,page.width,page.height])
      assert.ok(s.x > field.x && s.y > field.y && s.x + s.width < field.x + field.width &&
        s.y + s.height < field.y + field.height)
      const half = fit({ ...field, width: field.width / 2 }, page)
      assert.equal(coordinates(half,page).signature.height, s.height / 2)
    }
  }
})

test('bloqueia sobreposição, tamanho insuficiente, campo ausente e posição fora da página', () => {
  const [a,b,c] = preset('pair',1,pages[0])
  for (const invalid of [[a,b], [a,{...b,x:a.x},c], [a,b,{...c,x:-1}], [a,b,fit({...c,width:50},pages[0])]])
    assert.ok(validate(invalid,pages).size > 0)
  const moved = fit({...a,x:-200,y:5000}, pages[0])
  assert.equal(moved.x,0)
  assert.equal(moved.y + moved.height, pages[0].height)
})

test('a área útil precisa comportar a assinatura com a data abaixo', () => {
  const fields = preset('pair',1,pages[0])
  fields[0] = fit({ ...fields[0], width: 170 }, pages[0])
  assert.match(validate(fields,pages).get('ATESTO_1'), /assinatura com a data abaixo/)
  fields[0] = fit({ ...fields[0], width: 180 }, pages[0])
  assert.equal(validate(fields,pages).size, 0)
})

test('arraste conserva frações de ponto e respeita as bordas na página visível', () => {
  for (const page of pages) {
    const f = preset('pair', 1, page)[0]
    const moved = position(f, '', 2.125, -4.25, page)
    assert.equal(moved.x, f.x + 2.125)
    assert.equal(moved.y, f.y - 4.25)
    assert.equal(moved.width, f.width)
    const limited = position(f, '', -1000, 1000, page)
    assert.equal(limited.x, 0)
    assert.equal(limited.y, page.height - f.height)
  }
})

test('as quatro alças mantêm a proporção e o canto oposto, inclusive nos limites', () => {
  for (const page of pages) for (const f of preset('pair', 1, page)) {
    for (const edge of ['nw', 'ne', 'sw', 'se']) for (const delta of [-1000, -8.5, 11.25, 1000]) {
      const left = edge.includes('w'), top = edge.includes('n')
      const out = position(f, edge, left ? -delta : delta, top ? -delta : delta, page)
      assert.ok(Math.abs(out.x - f.x + (left ? out.width - f.width : 0)) < 1e-8)
      assert.ok(Math.abs(out.y - f.y + (top ? out.height - f.height : 0)) < 1e-8)
      assert.ok(Math.abs(out.height / out.width - f.height / f.width) < 1e-8)
      assert.ok(out.width >= 48 && out.x >= 0 && out.y >= 0)
      assert.ok(out.x + out.width <= page.width + 1e-8 && out.y + out.height <= page.height + 1e-8)
    }
  }
})
