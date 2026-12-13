export const ids = ['ATESTO_1', 'ATESTO_2', 'RECEBIMENTO'] as const
export type FieldId = typeof ids[number]
export const labels = { ATESTO_1: 'Atesto 1', ATESTO_2: 'Atesto 2', RECEBIMENTO: 'Recebimento' }
export type Page = { width: number; height: number; rotation: number }
export type Box = { x: number; y: number; width: number; height: number }
export type Field = Box & { id: FieldId; page: number }
export type Layout = { extra: boolean; fields: Field[] }
export type Preset = 'pair' | 'stack' | 'row'

// Medidas dos JPEGs incorporados na folha institucional. Área livre entre texto e bordas.
const templates = {
  ATESTO: { width: 364, height: 170, space: { x: 12, y: 55, width: 340, height: 74 } },
  RECEBIMENTO: { width: 282, height: 120, space: { x: 9, y: 23, width: 264, height: 89 } },
}
export const kind = (id: FieldId): keyof typeof templates => id === 'RECEBIMENTO' ? 'RECEBIMENTO' : 'ATESTO'
export function ratio(id: FieldId) {
  const t = templates[kind(id)]
  return t.height / t.width
}
export const clamp = (n: number, max: number) => Math.max(0, Math.min(n, max))

export function fit(field: Field, page: Page): Field {
  const r = ratio(field.id)
  const width = Math.min(page.width, page.height / r, Math.max(48, field.width))
  const height = width * r
  return { ...field, width, height, x: clamp(field.x, page.width - width), y: clamp(field.y, page.height - height) }
}

export function position(f: Field, edge: string, dx: number, dy: number, size: Page) {
  if (!edge) return fit({ ...f, x: f.x + dx, y: f.y + dy }, size)
  const left = edge.includes('w'), top = edge.includes('n')
  const r = ratio(f.id)
  const delta = ((left ? -dx : dx) + (top ? -dy : dy) * r) / (1 + r * r)
  const width = Math.min(Math.max(48, f.width + delta), left ? f.x + f.width : size.width - f.x,
    (top ? f.y + f.height : size.height - f.y) / r)
  return fit({ ...f, width, x: left ? f.x + f.width - width : f.x, y: top ? f.y + f.height - width * r : f.y }, size)
}

export function preset(type: Preset, page: number, size: Page): Field[] {
  const positions = {
    pair: [[0, 0], [1.07, 0], [.62, .54]],
    stack: [[0, 0], [0, .54], [1.07, .33]],
    row: [[0, 0], [1.07, 0], [2.14, .06]],
  }[type]
  const w = type === 'row' ? 2.97 : type === 'stack' ? 1.9 : 2.07
  const h = type === 'row' ? .47 : type === 'stack' ? 1.01 : .9
  const unit = Math.min(212, size.width * .9 / w, size.height * .9 / h)
  return ids.map((id, i) => fit({
    id, page, width: unit * (i === 2 ? .83 : 1), height: 0,
    x: (size.width - w * unit) / 2 + positions[i][0] * unit,
    y: (size.height - h * unit) / 2 + positions[i][1] * unit,
  }, size))
}

export function coordinates(field: Field, page: Page) {
  const type = kind(field.id)
  const { space, width } = templates[type]
  const k = field.width / width
  return { ...field, type, pageWidth: page.width, pageHeight: page.height, rotation: page.rotation,
    system: 'visible-page-pt-top-left-x-right-y-down' as const,
    signature: { x: field.x + space.x * k, y: field.y + space.y * k, width: space.width * k, height: space.height * k } }
}

export function validate(fields: Field[], pages: Page[]) {
  const issues = new Map<FieldId, string>()
  for (const id of ids) {
    const f = fields.find(item => item.id === id)
    const page = f && pages[f.page - 1]
    if (!f || !page || fields.filter(item => item.id === id).length !== 1 ||
      ![f.x, f.y, f.width, f.height].every(Number.isFinite) || f.x < 0 || f.y < 0 ||
      f.x + f.width > page.width + .001 || f.y + f.height > page.height + .001 ||
      Math.abs(f.height - f.width * ratio(id)) > .001) {
      issues.set(id, 'Confira a posição e os limites da página.')
      continue
    }
    const { signature } = coordinates(f, page)
    // Escala mínima de 0,5 em 64 pt úteis, mais 2 pt de margem acima e abaixo.
    if (signature.width < 96 || signature.height < 36) issues.set(id, 'Amplie o campo para acomodar a assinatura com a data abaixo.')
    if (fields.some(b => b.id !== id && b.page === f.page && f.x < b.x + b.width && b.x < f.x + f.width &&
      f.y < b.y + b.height && b.y < f.y + f.height)) issues.set(id, 'Separe os campos sobrepostos.')
  }
  if (fields.length !== 3) issues.set('ATESTO_1', 'Restaure os três campos obrigatórios.')
  return issues
}

// Só geometria, sem identificadores fiscais. Páginas relativas ao fim do DANFE.
export function remember(username: string, layout: Layout, pages: Page[]) {
  if (layout.extra) return
  const data = layout.fields.map(f => ({ offset: pages.length - f.page, x: f.x / pages[f.page - 1].width,
    y: f.y / pages[f.page - 1].height, width: f.width / pages[f.page - 1].width }))
  try { localStorage.setItem('fiora:atestados:' + username, JSON.stringify(data)) } catch { /* opcional */ }
}

export function recall(username: string, pages: Page[]): Field[] | undefined {
  try {
    const data = JSON.parse(localStorage.getItem('fiora:atestados:' + username) ?? 'null')
    if (!Array.isArray(data) || data.length !== 3) return
    const fields = ids.map((id, i) => {
      const { offset, x, y, width } = data[i]
      const page = pages.length - offset
      const size = pages[page - 1]
      return fit({ id, page, x: x * size.width, y: y * size.height, width: width * size.width, height: 0 }, size)
    })
    if (!validate(fields, pages).size) return fields
  } catch { return }
}
