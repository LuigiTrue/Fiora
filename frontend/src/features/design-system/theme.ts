export const colorNames = {
  primary: 'Menus e cabeçalhos', accent: 'Destaque dos botões', background: 'Fundo', card: 'Superfície',
  foreground: 'Texto', muted: 'Apoio', 'muted-foreground': 'Texto secundário',
  border: 'Divisória', input: 'Contorno', destructive: 'Erro',
}
export type Colors = Record<keyof typeof colorNames, string>
const rootTokens = getComputedStyle(document.documentElement)
export const officialPalette = Object.fromEntries(Object.keys(colorNames).map(name =>
  [name, rootTokens.getPropertyValue('--' + name).trim()]
)) as Colors

export const palettes: Record<string, Colors> = {
  'Fiora Vital · Claro': officialPalette,
  'Verde-petróleo': {
    primary: '#13554D', accent: '#BCE6A4', background: '#F3F5F1', card: '#FFFFFF', foreground: '#182D28',
    muted: '#E5ECE6', 'muted-foreground': '#51635C', border: '#CCD8CF', input: '#7B8E82', destructive: '#A13132',
  },
  'Azul clínico': {
    primary: '#234F79', accent: '#B3DFF1', background: '#F1F5F9', card: '#FBFDFF', foreground: '#1A2D42',
    muted: '#E0EAF2', 'muted-foreground': '#495F73', border: '#C5D5E2', input: '#74899D', destructive: '#AA3540',
  },
  'Terracota': {
    primary: '#853D29', accent: '#F4C98C', background: '#FAF4EB', card: '#FFFCF6', foreground: '#362821',
    muted: '#F2E4D4', 'muted-foreground': '#705748', border: '#DCCAB9', input: '#947D6A', destructive: '#9A2347',
  },
  'Neutra': {
    primary: '#373B40', accent: '#DADEE5', background: '#F4F4F5', card: '#FFFFFF', foreground: '#212327',
    muted: '#E6E7E9', 'muted-foreground': '#545961', border: '#D0D2D5', input: '#80848B', destructive: '#A13132',
  },
}
const clinicalBase: Colors = {
  ...palettes['Azul clínico'], background: '#F8FAFC', primary: '#1D4ED8', accent: '#0284C7',
  foreground: '#0F172A', card: '#FFFFFF', destructive: '#DC2626',
}

Object.assign(palettes, {
  'Clássico Hospitalar Moderno': {
    ...clinicalBase, background: '#F4F7F9', primary: '#0F4C81', accent: '#00A896', foreground: '#1E293B',
  },
  'Tecnologia Clínica': clinicalBase,
  'Tecnologia Clínica · âmbar': { ...clinicalBase, accent: '#F59E0B' },
  'Ergonomia e Foco': {
    ...palettes['Verde-petróleo'], background: '#F3F6F4', primary: '#1E3A3A', accent: '#10B981', foreground: '#1F2937', destructive: '#DC2626',
  },
  'Executivo e Sobriedade': {
    ...clinicalBase, background: '#F1F5F9', primary: '#1E293B', accent: '#4F46E5', foreground: '#0F172A',
  },
  'Clean e Minimalista': {
    ...clinicalBase, background: '#F9FAFB', primary: '#FFFFFF', card: '#FFFFFF', border: '#E2E8F0', accent: '#0E7490', foreground: '#111827',
  },
} satisfies Record<string, Colors>)

export const stockStatus = {
  critical: { label: 'Crítico / Vencido', color: '#DC2626', background: '#FEE2E2' },
  warning: { label: 'Atenção / Estoque baixo', color: '#D97706', background: '#FEF3C7' },
  regular: { label: 'Regular / Concluído', color: '#059669', background: '#D1FAE5' },
} as const

// Pares de cores do WebGradients, suavizados sobre o fundo da paleta ativa.
const gradientPairs = [
  ['Cadeia fria', '#A1C4FD', '#C2E9FB', 120],
  ['Farmácia satélite', '#84FAB0', '#8FD3F4', 135],
  ['Aço hospitalar', '#CFD9DF', '#E2EBF0', 0],
  ['Luz de enfermaria', '#FDFBFB', '#EBEDEE', 120],
  ['Separação de lotes', '#E0C3FC', '#8EC5FC', 115],
  ['Entrega ao setor', '#A8EDEA', '#FED6E3', 35],
  ['Reserva técnica', '#F5F7FA', '#C3CFE2', 135],
  ['Conferência de caixas', '#FDFCFB', '#E2D1C3', 135],
  ['Reposição matinal', '#FDDB92', '#D1FDFF', 90],
  ['Abastecimento', '#43E97B', '#38F9D7', 110],
] as const
export const gradients = Object.fromEntries(gradientPairs.map(([name, start, end, angle]) => [
  name, 'linear-gradient(' + angle + 'deg, color-mix(in srgb, ' + start + ' 52%, var(--background)), color-mix(in srgb, ' + end + ' 34%, var(--background)))',
]))
export const fonts = {
  inter: { label: 'Inter', family: '"Inter Variable", system-ui, sans-serif' },
  sans: { label: 'Geist', family: '"Geist Variable", system-ui, sans-serif' },
  source: { label: 'Source Sans 3', family: '"Source Sans 3 Variable", system-ui, sans-serif' },
  atkinson: { label: 'Atkinson Hyperlegible Next', family: '"Atkinson Hyperlegible Next Variable", system-ui, sans-serif' },
  archivo: { label: 'Archivo Narrow', family: '"Archivo Narrow Variable", system-ui, sans-serif' },
  montagu: { label: 'Montagu Slab', family: '"Montagu Slab Variable", Georgia, serif' },
  serif: { label: 'Serifada do sistema', family: 'Georgia, "Times New Roman", serif' },
}
export type FontId = keyof typeof fonts

export const styles = ['Flat Design', 'Glassmorphism', 'Neumorphism', 'Claymorphism', 'Neobrutalism', 'Bento Grid'] as const
export const logisticsFlowBackground = 'Logistics Flow'
export const backgrounds = ['Liso', 'Grade de estoque', 'Rotas de distribuição', logisticsFlowBackground] as const

// Luminância relativa sRGB para escolher texto preto ou branco em superfícies coloridas.
function luminance(hex: string) {
  const channels = [1, 3, 5].map(offset => {
    const value = parseInt(hex.slice(offset, offset + 2), 16) / 255
    return value <= 0.04045 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2]
}

function ink(hex: string) {
  return luminance(hex) > 0.179 ? '#000000' : '#FFFFFF'
}

export function themeTokens(colors: Colors, background: string, font: FontId) {
  const mark = luminance(colors.primary) > 0.55 ? colors.foreground : colors.primary
  const statusTokens = Object.fromEntries(Object.entries(stockStatus).flatMap(([key, status]) => [
    ['status-' + key, status.color], ['status-' + key + '-background', status.background],
  ]))
  return Object.fromEntries(Object.entries({
    ...colors, ...statusTokens, 'lab-mark': mark, 'font-sans': fonts[font].family,
    ...(background && gradients[background] ? { 'lab-gradient': gradients[background] } : {}),
    'primary-foreground': ink(colors.primary), 'accent-foreground': ink(colors.accent),
    'card-foreground': colors.foreground, popover: colors.card, 'popover-foreground': colors.foreground,
    secondary: colors.muted, 'secondary-foreground': colors.foreground, ring: mark,
  }).map(([name, value]) => ['--' + name, value]))
}
