import { PageTabList } from '@/components/ui/PageTabList'
import { useEffect, useRef, useState } from 'react'
import { AnimatePresence, motion } from 'motion/react'
import { useLabReducedMotion } from './useLabReducedMotion'
import { LotProgress } from '@/components/shared/LotProgress'
import { Avatar, Dialog, Tabs } from 'radix-ui'
import { ArrowDownUp, ArrowRight, Check, ChevronRight, FileText, ListRestart, Paperclip, Search, X } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { count } from '@/lib/format'
import { DashboardPreview } from './DashboardPreview'
import { SamplePanel } from './SamplePanel'

export const shipments = [
  { lot: 'RP-041', status: 'regular' as const, item: 'Luvas de procedimento', unit: 'Centro cirúrgico', quantity: 120, owner: 'Ana Lima', step: 1 },
  { lot: 'RP-042', status: 'regular' as const, item: 'Compressas estéreis', unit: 'Enfermaria', quantity: 80, owner: 'Ivo Reis', step: 2 },
  { lot: 'RP-043', status: 'critical' as const, item: 'Seringas de 10 mL', unit: 'Farmácia satélite', quantity: 60, owner: 'Lia Dias', step: 0 },
  { lot: 'RP-044', status: 'warning' as const, item: 'Máscaras cirúrgicas', unit: 'Pronto atendimento', quantity: 40, owner: 'Ana Lima', step: 1 },
]
const tabs = [
  { id: 'dashboard', label: 'Dashboard' },
  { id: 'estoque', label: 'Estoque' },
  { id: 'rastreio', label: 'Rastreio' },
  { id: 'amostras', label: 'Amostras' },
] as const
const stages = ['Recebido', 'Em separação', 'Entregue']
type Shipment = (typeof shipments)[number]
type Notify = (message: string) => void
type Attachment = { id: number; name: string; size: number }

function LotTrace({ shipment, step, advance, files, add, remove }: {
  shipment: Shipment; step: number; advance: () => void; files: Attachment[]
  add: (files: File[]) => void; remove: (id: number) => void
}) {
  const reducedMotion = useLabReducedMotion()
  const percent = Math.round((step + 1) / stages.length * 100)
  return <div className="lot-trace">
    <div className="trace-owner"><Avatar.Root className="lab-avatar"><Avatar.Fallback key={shipment.owner}>{shipment.owner.split(' ').map(n => n[0]).join('')}</Avatar.Fallback></Avatar.Root>
      <span><small>Responsável</small><strong>{shipment.owner}</strong></span></div>
    <LotProgress label="Progresso do lote" value={percent} />
    <ol className="trace-stages" aria-label="Histórico de rastreio">{stages.map((stage, index) =>
      <li key={stage} data-complete={index <= step} aria-current={index === step ? 'step' : undefined}>
        <span className="trace-mark">{index <= step && <Check size={12} />}</span><span>{stage}</span>
        <small>{index === step ? 'Atual' : index < step ? 'Concluído' : 'Pendente'}</small>
      </li>)}</ol>
    <Button type="button" variant="outline" disabled={step === stages.length - 1} onClick={advance}>Avançar etapa <ArrowRight /></Button>
    <div className="trace-files"><h4><Paperclip size={16} /> Anexos do lote</h4>
      <label className="attachment-input">Selecionar arquivos locais<input type="file" multiple onChange={e => {
        add(Array.from(e.currentTarget.files ?? [])); e.currentTarget.value = ''
      }} /></label>
      <small>Somente nome e tamanho ficam nesta prévia.</small>
      <ul><AnimatePresence initial={false}>{files.map(file => <motion.li key={file.id}
        initial={reducedMotion ? false : { opacity: 0, y: 4 }} animate={{ opacity: 1, y: 0 }}
        exit={reducedMotion ? { opacity: 1 } : { opacity: 0, y: -3 }} transition={{ duration: reducedMotion ? 0 : .15 }}><FileText size={15} /><span>{file.name} <small>({count(file.size)} B)</small></span>
        <button type="button" aria-label={'Remover ' + file.name} onClick={() => remove(file.id)}><X size={16} /></button></motion.li>)}</AnimatePresence></ul>
    </div>
  </div>
}

type Props = { tab: string; changeTab: (tab: string) => void; notify: Notify }
export function DeliveryPreview({ tab, changeTab, notify }: Props) {
  const [selected, setSelected] = useState(shipments[0].lot)
  const [steps, setSteps] = useState<Record<string, number>>({})
  const [files, setFiles] = useState<Record<string, Attachment[]>>({})
  const [query, setQuery] = useState('')
  const [sort, setSort] = useState<'ascending' | 'descending' | 'none'>('none')
  const [loading, setLoading] = useState(false)
  const [sheet, setSheet] = useState(false)
  const nextFile = useRef(0)
  const lastTrigger = useRef<HTMLButtonElement | null>(null)
  const shipment = shipments.find(row => row.lot === selected)!
  const step = steps[selected] ?? shipment.step
  const matches = shipments.filter(row => [row.lot, row.item, row.unit].join(' ').toLocaleLowerCase('pt-BR').includes(query.trim().toLocaleLowerCase('pt-BR')))
  if (sort !== 'none') matches.sort((a, b) => (sort === 'ascending' ? 1 : -1) * a.item.localeCompare(b.item, 'pt-BR'))
  useEffect(() => {
    if (!loading) return
    const timer = window.setTimeout(() => setLoading(false), 1200)
    return () => window.clearTimeout(timer)
  }, [loading])

  // Uma notificação de anexo pode estar acima do diálogo na pilha do Radix.
  // Escape deve devolver o usuário ao lote mesmo durante essa confirmação.
  useEffect(() => {
    if (!sheet) return
    function closeOnEscape(event: KeyboardEvent) {
      if (event.key !== 'Escape' || event.isComposing) return
      event.preventDefault()
      event.stopPropagation()
      setSheet(false)
    }
    window.addEventListener('keydown', closeOnEscape, true)
    return () => window.removeEventListener('keydown', closeOnEscape, true)
  }, [sheet])

  const trace = <LotTrace shipment={shipment} step={step} files={files[selected] ?? []}
    advance={() => { setSteps({ ...steps, [selected]: Math.min(step + 1, 2) }); notify('Etapa do lote ' + selected + ' atualizada.') }}
    add={items => {
      const added = items.map(file => ({ id: ++nextFile.current, name: file.name, size: file.size }))
      setFiles(current => ({ ...current, [selected]: [...(current[selected] ?? []), ...added] }))
      if (added.length) notify('Anexos adicionados ao lote ' + selected + '.')
    }}
    remove={id => setFiles(current => ({ ...current, [selected]: current[selected].filter(file => file.id !== id) }))} />

  return <section id="operacao" className="lab-panel operations" tabIndex={-1} aria-labelledby="operations-title">
    <h2 id="operations-title">Central de distribuição</h2>
    <Tabs.Root value={tab} onValueChange={changeTab}>
      <PageTabList label="Áreas da central" tabs={tabs} />
      <Tabs.Content value="dashboard"><DashboardPreview inventory={shipments} /></Tabs.Content>
      <Tabs.Content value="estoque">
        <div className="table-tools"><label><Search size={16} /><Input aria-label="Filtrar por lote, item ou destino" placeholder="Filtrar lotes" value={query} onChange={e => setQuery(e.target.value)} /></label>
          <Button variant="outline" disabled={loading} onClick={() => setLoading(true)}><ListRestart />Simular carga</Button></div>
        <div role="status" className="sr-only">{loading ? 'Carregando lotes' : matches.length + ' lotes encontrados'}</div>
        <div className="data-scroll" aria-busy={loading}>
          <table className="lab-table"><caption className="sr-only">Lotes de demonstração</caption>
            <thead><tr><th scope="col" aria-sort={sort}><button onClick={() => setSort(sort === 'ascending' ? 'descending' : 'ascending')}>Material <ArrowDownUp size={13} /></button></th><th scope="col">Destino</th><th scope="col">Etapa</th><th scope="col"><span className="sr-only">Detalhes</span></th></tr></thead>
            <tbody key={loading ? 'skeleton' : 'data'}>{loading ? shipments.map(row => <tr key={row.lot} aria-hidden="true">{[0,1,2,3].map(n => <td key={n}><span className="lab-skeleton" /></td>)}</tr>)
              : matches.map(row => <tr key={row.lot}><td><strong>{row.item}</strong><code>{row.lot}</code></td><td>{row.unit}</td><td><span className="stage-tag">{stages[steps[row.lot] ?? row.step]}</span></td>
                <td><button className="row-open" aria-label={'Abrir lote ' + row.lot} onClick={e => { lastTrigger.current = e.currentTarget; setSelected(row.lot); setSheet(true) }}><ChevronRight size={18} /></button></td></tr>)}</tbody>
          </table>
        </div>
        {!loading && !matches.length && <p className="empty-results">Nenhum lote encontrado. <button onClick={() => setQuery('')}>Limpar busca</button></p>}
      </Tabs.Content>
      <Tabs.Content value="rastreio"><label className="lot-select">Lote em rastreio<select value={selected} onChange={e => setSelected(e.target.value)}>{shipments.map(row => <option key={row.lot} value={row.lot}>{row.lot} · {row.item}</option>)}</select></label>{trace}</Tabs.Content>
      <Tabs.Content value="amostras" forceMount hidden={tab !== 'amostras'}><SamplePanel /></Tabs.Content>
    </Tabs.Root>
    <Dialog.Root open={sheet} onOpenChange={setSheet}>
      <Dialog.Portal container={lastTrigger.current?.closest<HTMLDivElement>('.design-lab')}><Dialog.Overlay className="sheet-overlay" /><Dialog.Content className="lab-sheet lab-panel" onCloseAutoFocus={event => { event.preventDefault(); lastTrigger.current?.focus() }}>
        <div className="sheet-heading"><code>{selected}</code><Dialog.Close aria-label="Fechar detalhes"><X size={20} /></Dialog.Close></div>
        <Dialog.Title>{shipment.item}</Dialog.Title><Dialog.Description>{shipment.quantity} unidades para {shipment.unit}.</Dialog.Description>
        {trace}
      </Dialog.Content></Dialog.Portal>
    </Dialog.Root>
  </section>
}
