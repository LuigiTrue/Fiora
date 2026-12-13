import { useState } from 'react'
import { ChevronDown, Copy, SlidersHorizontal } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { backgrounds, colorNames, fonts, gradients, palettes, styles, themeTokens, type Colors, type FontId } from './theme'

type Props = {
  colors: Colors
  changeColors: (colors: Colors) => void
  styleName: string
  setStyleName: (value: string) => void
  background: string
  setBackground: (value: string) => void
  font: FontId
  setFont: (value: FontId) => void
  notify: (message: string) => void
}

export function ThemeControls({ colors, changeColors, styleName, setStyleName, background, setBackground, font, setFont, notify }: Props) {
  const [mobileOpen, setMobileOpen] = useState(false)
  const [showCodes, setShowCodes] = useState(false)
  const preset = Object.entries(palettes).find(([, palette]) => Object.keys(colorNames).every(key =>
    palette[key as keyof Colors] === colors[key as keyof Colors]))?.[0]
  const css = ':root {\n' + Object.entries(themeTokens(colors, background, font)).map(([key, value]) => '  ' + key + ': ' + value + ';').join('\n') + '\n}'
  async function copy() {
    try {
      await navigator.clipboard.writeText(css)
      notify('Tokens CSS copiados.')
    } catch {
      setShowCodes(true)
      notify('Selecione o código e copie manualmente.')
    }
  }
  return <aside className="lab-controls lab-panel" aria-labelledby="controls-title">
    <h2 id="controls-title"><SlidersHorizontal size={18} /> Aparência
      <button className="mobile-controls-toggle" aria-controls="lab-controls-body" aria-expanded={mobileOpen} onClick={() => setMobileOpen(!mobileOpen)}>{mobileOpen ? 'Recolher' : 'Ajustar'} <ChevronDown size={15} /></button>
    </h2>
    <div id="lab-controls-body" className="lab-control-body" data-open={mobileOpen}>
      <label className="lab-palette-select">Paleta
        <select aria-label="Paleta" value={preset ?? ''} onChange={e => changeColors(palettes[e.target.value])}>
          {!preset && <option value="">Personalizada</option>}
          {Object.keys(palettes).map(name => <option key={name}>{name}</option>)}
        </select>
        <span className="palette-strip" aria-hidden="true">{[colors.primary, colors.accent, colors.background, colors.card, colors.foreground].map((color, index) =>
          <i key={index} style={{ backgroundColor: color }} />)}</span>
      </label>
      <label>Estilo dos componentes<select aria-label="Estilo dos componentes" value={styleName} onChange={e => setStyleName(e.target.value)}>{styles.map(s => <option key={s}>{s}</option>)}</select></label>
      <label>Background<select aria-label="Background" value={background} onChange={e => setBackground(e.target.value)}><optgroup label="Superfícies">{backgrounds.map(s => <option key={s}>{s}</option>)}</optgroup><optgroup label="Gradientes">{Object.keys(gradients).map(name => <option key={name}>{name}</option>)}</optgroup></select></label>
      <label className="lab-font-select">Tipografia
        <select aria-label="Tipografia" value={font} onChange={e => setFont(e.target.value as FontId)}>
          {Object.entries(fonts).map(([id, face]) => <option key={id} value={id}>{face.label}</option>)}
        </select>
      </label>
      <details className="lab-colors" open={showCodes} onToggle={e => setShowCodes(e.currentTarget.open)}>
        <summary>Cores e códigos <ChevronDown size={15} /></summary>
        {Object.entries(colorNames).map(([key, label]) => <label key={key}>
          <input aria-label={label} type="color" value={colors[key as keyof Colors]} onChange={e => changeColors({ ...colors, [key]: e.target.value.toUpperCase() })} />
          {label}<code>{colors[key as keyof Colors]}</code>
        </label>)}
        <label>Tokens CSS<textarea aria-label="Tokens CSS" readOnly value={css} rows={5} onFocus={e => e.target.select()} /></label>
      </details>
      <Button type="button" onClick={copy}><Copy />Copiar tokens CSS</Button>
    </div>
  </aside>
}
