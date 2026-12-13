// Standalone SVGs include outlined lettering so exports do not depend on installed fonts.
import { readFileSync, writeFileSync } from 'node:fs'
const read = path => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'))
const art = read('./geometry.json')
const symbolFile = new URL('../../public/brand/fiora-vital-icon.svg', import.meta.url)
const symbol = readFileSync(symbolFile, 'utf8')
// The nested SVG keeps the source viewBox and rotation center at every lockup size.
function embeddedSymbol(ink) {
  const sized = symbol.trim().replace(/<svg\b[^>]*>/, '<svg width="136" height="136" viewBox="0 0 100 100">')
    .replace(/\s*<title[^>]*>[^<]*<\/title>/, '')
  return ink ? sized.replace(/fill="url\(#[^)]+\)"/g, 'fill="' + ink + '"') : sized
}
function copySymbol(file) {
  writeFileSync(new URL('../../public/brand/' + file + '.svg', import.meta.url), symbol)
}
const color = read('../../src/brand/palette.json')
const path = (d, fill) => '<path fill="' + fill + '" d="' + d + '"/>'
function gradient(id, start, end, reverse = false) {
  return `<linearGradient id="${id}" x1="0" y1="${reverse ? 1 : 0}" x2="1" y2="${reverse ? 0 : 1}"><stop stop-color="${start}"/><stop offset="1" stop-color="${end}"/></linearGradient>`
}
function save(file, width, height, body, title = 'Fiora Vital') {
  writeFileSync(new URL('../../public/brand/' + file + '.svg', import.meta.url),
    `<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}" role="img"><title>${title}</title>${body}</svg>\n`)
}
function artwork(dark, mono = false) {
  const ink = dark ? color.base : color.primary
  const teal = dark ? color.accent : '#087D7B'
  const defs = '<defs>' + gradient('vital', teal, dark ? color.secondary : '#087572') + '</defs>'
  const modules = embeddedSymbol(mono ? ink : undefined)
  const name = art.name.map((d,i) => path(d, i && !mono ? 'url(#vital)' : ink)).join('')
  const descriptor = (d, x, y, scale) => `<g transform="translate(${x} ${y}) scale(${scale})">${path(d,ink)}</g>`
  const group = (x,y,scale,content) => `<g transform="translate(${x} ${y}) scale(${scale})">${content}</g>`
  const horizontal = group(0,0,1,modules) + group(143,88,.072,name) +
    `<path stroke="${mono ? ink : color.secondary}" stroke-width="2" d="M148 98v28"/>` + descriptor(art.descriptor,160,118,.00725)
  const vertical = group(85,0,.82,modules) + group(9,171,.055,name) +
    `<path stroke="${mono ? ink : teal}" stroke-width="2" d="M118 190h48"/>` +
    descriptor(art.descriptorTop,37,217,.0067) + descriptor(art.descriptorBottom,90,235,.0067)
  const compact = group(0,0,1,modules) + group(143,95,.072,name)
  return {defs, modules, horizontal, compact, vertical}
}
for (const dark of [false,true]) {
  const tone = dark ? 'dark' : 'light'
  for (const mono of [false,true]) {
    const {defs,modules,horizontal,compact,vertical} = artwork(dark,mono)
    const suffix = (mono ? '-mono-' : '-') + tone
    if (mono) save('symbol'+suffix,136,136,modules)
    else copySymbol('symbol'+suffix)
    if (!mono) save('compact'+suffix,508,136,defs+compact)
    save('horizontal'+suffix,508,136,defs+horizontal)
    save('vertical'+suffix,284,242,defs+vertical)
  }
}
const {defs,vertical} = artwork(true)
copySymbol('app-icon')
copySymbol('favicon')
const facade = `<defs><clipPath id="facade"><path d="M119 683l271-147v193H119z"/></clipPath>
  <pattern id="glass" width="39" height="44" patternUnits="userSpaceOnUse" patternTransform="skewY(-18)">
    <rect width="39" height="44" fill="url(#fold)"/><path d="M0 44V0h39" fill="none" stroke="${color.primary}" stroke-width="4"/>
  </pattern></defs>
  <g clip-path="url(#facade)"><rect x="119" y="536" width="271" height="193" fill="url(#glass)"/>
  <path d="M119 683l271-147v51l-271 129z" fill="${color.secondary}" opacity=".8"/>
  <path d="M350 570l9-4v-10l8-4v10l9-4v8l-9 4v10l-8 4v-10l-9 4z" fill="${color.base}"/></g>`
save('splash',390,780,defs + '<defs>' + gradient('fold',color.primary,color.secondary) + '</defs>' +
  `<rect width="390" height="780" fill="${color.primary}"/><path fill="url(#fold)" d="M0 0h161L0 177zM0 650c147 64 207 18 390-99v229H0z"/>
  ${facade}<path fill="url(#fold)" d="M0 618c132 38 215 174 390 73v89H0z"/><path fill="${color.primary}" d="M0 668q161 160 390 57v55H0z"/>
  <g transform="translate(63 251) scale(.93)">${vertical}</g>`)
