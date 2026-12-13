import { useEffect, useRef, useState, type CSSProperties } from 'react'
import { Toast } from 'radix-ui'
import { Activity, ChartColumn, ArrowUpRight, Boxes, Check, FlaskConical, Package, Route, Warehouse, X } from 'lucide-react'
import { Brand } from '@/brand/Brand'
import { identity } from '@/brand/appearance'
import { LogisticsFlow } from '@/components/effects/LogisticsFlow'
import MagicBento from '@/components/effects/MagicBento'
import BranchedMenu from '@/components/effects/BranchedMenu'
import { DeliveryPreview, shipments } from './DeliveryPreview'
import { ThemeControls } from './ThemeControls'
import { backgrounds, officialPalette, logisticsFlowBackground, styles, themeTokens, type FontId } from './theme'
import './lab.css'
import './lab-motion.css'

const sections = [{ label: 'Central de distribuição', children: [
  { value: 'dashboard', label: 'Dashboard', icon: <ChartColumn size={15} /> },
  { value: 'estoque', label: 'Estoque', icon: <Boxes size={15} /> },
  { value: 'rastreio', label: 'Rastreio', icon: <Route size={15} /> },
  { value: 'amostras', label: 'Amostras', icon: <FlaskConical size={15} /> },
] }]

function SupplyDiagram() {
  // Vista isométrica de três posições de estoque sobre uma malha de distribuição.
  return <svg className="supply-diagram" viewBox="0 0 290 166" aria-hidden="true">
    <defs>
      <pattern id="lab-mesh" width="40" height="23" patternUnits="userSpaceOnUse"><path d="M0 0 40 23 M40 0 0 23" fill="none" stroke="currentColor" strokeWidth=".55" opacity=".3" /></pattern>
      <g id="lab-crate" stroke="var(--primary)" strokeWidth="1.3" strokeLinejoin="round">
        <path d="m0 0 34 -19 34 19 -34 20z" fill="var(--accent)" />
        <path d="m0 0 34 20v32L0 32z" fill="color-mix(in srgb,var(--accent) 76%,var(--primary))" />
        <path d="m34 20 34 -20v32L34 52z" fill="color-mix(in srgb,var(--accent) 46%,var(--primary))" />
        <path d="m12 -7 34 19 8 -5 -34 -19z" fill="var(--primary)" opacity=".48" stroke="none" />
        <path d="m6 19 13 7v5L6 24z" fill="var(--primary)" stroke="none" />
      </g>
    </defs>
    <rect x="4" y="0" width="282" height="166" fill="url(#lab-mesh)" />
    <path d="m9 95 59 34 41 -24 48 28 104 -60" fill="none" stroke="var(--accent)" strokeWidth="2" strokeDasharray="4 4" />
    <g fill="var(--accent)"><circle cx="9" cy="95" r="3.5" /><circle cx="261" cy="73" r="3.5" /></g>
    <use href="#lab-crate" x="106" y="51" /><use href="#lab-crate" x="141" y="71" /><use href="#lab-crate" x="71" y="72" /><use href="#lab-crate" x="106" y="91" /><use href="#lab-crate" x="106" y="59" />
  </svg>
}

export default function DesignLab() {
  const [colors, setColors] = useState(officialPalette)
  const [font, setFont] = useState<FontId>('inter')
  const [styleName, setStyleName] = useState<string>(styles[0])
  const [background, setBackground] = useState<string>(backgrounds[0])
  const [tab, setTab] = useState('dashboard')
  const [toast, setToast] = useState({ id: 0, message: '' })
  const navTarget = useRef<HTMLDivElement>(null)
  function notify(message: string) { setToast(prev => ({ id: prev.id + 1, message })) }
  useEffect(() => { document.title = 'Laboratório visual · ' + identity.name }, [])
  const metrics = [
    { label: 'Lotes em estoque', value: shipments.length, unit: 'lotes', icon: <Boxes size={19} /> },
    { label: 'Volume previsto', value: shipments.reduce((sum, row) => sum + row.quantity, 0), unit: 'un.', icon: <Package size={19} /> },
    { label: 'Destinos atendidos', value: new Set(shipments.map(s => s.unit)).size, unit: 'setores', icon: <Route size={19} /> },
  ]
  return <div className="design-lab" style={themeTokens(colors, background, font) as CSSProperties} data-style={styleName} data-background={background}>
    {background === logisticsFlowBackground && <LogisticsFlow />}
    <a className="lab-skip" href="#fundamentos">Ir para as amostras</a>
    <header className="lab-top"><div className="lab-width">
      <Brand inverse />
      <span className="lab-location"><FlaskConical size={15} /> Desenvolvimento</span>
    </div></header>
    <main className="lab-width">
      <div className="lab-intro"><h1>Laboratório visual<span aria-hidden="true">.</span></h1></div>
      <div className="lab-workbench">
        <div className="lab-side">
          <ThemeControls colors={colors} changeColors={setColors} styleName={styleName} setStyleName={setStyleName} background={background} setBackground={setBackground} font={font} setFont={setFont} notify={notify} />
          <div className="lab-nav"><h2>Navegar na prévia</h2><BranchedMenu items={sections} defaultActive={tab} activeValue={tab}
            onSelect={value => { setTab(value); navTarget.current?.focus(); navTarget.current?.scrollIntoView({ block: 'start' }) }}
            color="var(--foreground)" accentColor="var(--lab-mark)" lineColor="var(--input)" /></div>
        </div>
        <div id="fundamentos" className="lab-preview" tabIndex={-1}>
          <div className="preview-label"><span><Activity size={16} /> Prévia de componentes</span><small>Dados fictícios</small></div>
          <div className="lab-banner">
            <div className="banner-copy"><span><Warehouse size={16} /> Almoxarifado central</span>
              <h2>Fluxo de<br />suprimentos</h2>
              <button onClick={() => { setTab('rastreio'); navTarget.current?.focus(); navTarget.current?.scrollIntoView() }}>Rastrear lote <ArrowUpRight size={16} /></button>
            </div><SupplyDiagram />
          </div>
          <MagicBento className="lab-bento" items={metrics.map(metric => ({
            id: metric.label, content: <div className="metric-content"><span className="metric-icon">{metric.icon}</span>
              <p>{metric.label}</p><div className="metric-value">{metric.value} <small>{metric.unit}</small></div></div>,
          }))} columns={3} rowHeight={126} gap={12} radius={14} theme="light" glowColor={colors.primary} intro={false} clickEffect={false} />
          <div ref={navTarget} tabIndex={-1} className="operations-target"><DeliveryPreview tab={tab} changeTab={setTab} notify={notify} /></div>
        </div>
      </div>
    </main>
    <Toast.Provider label="Notificação" swipeDirection="right">
      {toast.message && <Toast.Root key={toast.id} className="lab-toast lab-panel" defaultOpen><Check size={18} />
        <Toast.Title>{toast.message}</Toast.Title><Toast.Close aria-label="Fechar notificação"><X size={15} /></Toast.Close>
      </Toast.Root>}
      <Toast.Viewport label="Notificações ({hotkey})" className="lab-toast-view" />
    </Toast.Provider>
  </div>
}
