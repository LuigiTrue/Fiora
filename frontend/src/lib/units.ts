/**
 * Mapa único das unidades de medida. O banco traz a mesma unidade escrita de vários jeitos ("COMPRIMIDO", "COMPRIMI DO",
 * "COMPRIDO"); a tela mostra sempre a sigla, com a descrição em tooltip. É só apresentação: o valor original segue para a API,
 * e a equivalência usada nas contas continua no backend (FamilyMatching.cs).
 */

export type UnitInfo = {
  sigla: string
  name: string
}

// Sigla, descrição e as grafias aceitas, já sem acento, espaço, ponto, hífen ou barra.
const table: [sigla: string, name: string, aliases: string][] = [
  ['UN', 'Unidade', 'UND UNI UNID UNIDADE UNIDADES'],
  ['CP', 'Comprimido', 'CPR COMP COMPR COMPRIMIDO COMPRIMIDOS COMPRIDO'],
  ['CAPS', 'Cápsula', 'CAP CAPSULA CAPSULAS'],
  ['AMP', 'Ampola', 'AMPOLA AMPOLAS'],
  ['FA', 'Frasco-ampola', 'FRASCOAMPOLA FRASCOSAMPOLA FRASCOSAMPOLAS FRAMP'],
  ['FR', 'Frasco', 'FRS FRASCO FRASCOS'],
  ['CX', 'Caixa', 'CAIXA CAIXAS'],
  ['PCT', 'Pacote', 'PACOTE PACOTES'],
  ['ENV', 'Envelope', 'ENVELOPE ENVELOPES'],
  ['SACHE', 'Sachê', 'SACHES'],
  ['BOLSA', 'Bolsa', 'BOL BOLSAS'],
  ['TB', 'Tubo ou bisnaga', 'TUBO TUBOS BISNAGA BISNAGAS BISN'],
  ['RL', 'Rolo', 'ROLO ROLOS'],
  ['GL', 'Galão', 'GALAO GALOES'],
  ['PAR', 'Par', 'PARES'],
  ['PC', 'Peça', 'PECA PECAS'],
  ['SER', 'Seringa', 'SERINGA SERINGAS'],
  ['KIT', 'Kit', 'KITS'],
  ['JG', 'Jogo', 'JOGO JOGOS'],
  ['CJ', 'Conjunto', 'CONJUNTO CONJUNTOS'],
  ['BL', 'Blister', 'BLISTER BLISTERS'],
  ['LATA', 'Lata', 'LATAS'],
  ['POTE', 'Pote', 'POTES'],
  ['FD', 'Fardo', 'FARDO FARDOS'],
  ['RESMA', 'Resma', 'RESMAS'],
  ['DZ', 'Dúzia', 'DUZIA DUZIAS'],
  ['ML', 'Mililitro', 'MILILITRO MILILITROS'],
  ['L', 'Litro', 'LT LITRO LITROS'],
  ['G', 'Grama', 'GR GRAMA GRAMAS'],
  ['KG', 'Quilograma', 'KILO QUILO QUILOS QUILOGRAMA QUILOGRAMAS KILOGRAMA'],
  ['M', 'Metro', 'MT METRO METROS'],
]

/** Peso, volume e comprimento só pela grafia exata: em "MILIGRAMA" e "KILOGRAMA", duas letras mudam a ordem de grandeza. */
const MEASURES = new Set(['ML', 'L', 'G', 'KG', 'M'])

const known = new Map<string, UnitInfo>()
for (const [sigla, name, aliases] of table)
  for (const key of [sigla, ...aliases.split(' ')]) known.set(key, { sigla, name })

const normalize = (unit: string) => unit.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toUpperCase().replace(/[\s.\-/]+/g, '')

/** Distância de edição, limitada: para assim que passa de `max`. */
function distance(a: string, b: string, max: number) {
  if (Math.abs(a.length - b.length) > max) return max + 1
  let row = Array.from({ length: b.length + 1 }, (_, i) => i)
  for (let i = 1; i <= a.length; i++) {
    const next = [i]
    for (let j = 1; j <= b.length; j++)
      next[j] = Math.min(row[j] + 1, next[j - 1] + 1, row[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1))
    if (Math.min(...next) > max) return max + 1
    row = next
  }
  return row[b.length]
}

/**
 * Erro de digitação só em palavra longa: entre siglas curtas, uma letra separa AMP de CAP. Palavra que empata entre duas
 * unidades diferentes fica sem mapa; trocar a unidade muda o significado da quantidade.
 */
function closest(key: string): UnitInfo | null {
  if (key.length < 6 || /\d/.test(key)) return null
  const max = key.length >= 8 ? 2 : 1
  let best = max + 1
  let found: UnitInfo | null = null
  for (const [alias, info] of known) {
    if (alias.length < 6 || MEASURES.has(info.sigla)) continue
    const d = distance(key, alias, max)
    if (d > max || d > best) continue
    if (d === best && found && found.sigla !== info.sigla) found = null
    else if (d < best || !found) found = info
    best = d
  }
  return found
}

const cache = new Map<string, UnitInfo | null>()

/** Sigla e descrição da unidade, ou nulo quando ela não está no mapa. */
export function unitInfo(unit?: string | null): UnitInfo | null {
  const key = normalize(unit ?? '')
  if (!key) return null
  let info = cache.get(key)
  if (info === undefined) cache.set(key, info = known.get(key) ?? closest(key))
  return info
}

/** Texto da unidade para a tela: a sigla ou, sem mapa, o texto original. */
export const unitLabel = (unit?: string | null) => unitInfo(unit)?.sigla ?? unit?.trim() ?? ''
