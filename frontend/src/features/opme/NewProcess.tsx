import { useEffect, useMemo, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { FileArchive, FolderPlus, ScanSearch, TriangleAlert } from 'lucide-react'
import { saveSupplier, suppliers as readSuppliers, type OpmeSupplier } from '@/api/opme'
import { SectionPanel } from '@/components/fiora/shared'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { useRun } from '@/features/capture/supporting/shared'
import type { Destination } from '@/features/capture/destination'
import { TableFooter, usePaged } from '@/features/home-dashboard/parts'
import { StockSelect } from '@/features/stock/StockSelect'
import { date, money, plural } from '@/lib/format'
import { analyze, createFolders, problemOf, shortSupplier, unpack, type Created, type Draft, type Slip } from './incoming'
import { monthKey, monthLabel, months } from './names'
import { BackLink, FolderNotice, OpenFile, Progress } from './parts'
import type { FolderState } from './useFolder'

type Reference = { year: number; month: number }
const levels: Record<string, string> = { nota: 'Boleto com o número da nota', unico: 'Único com este valor e vencimento', ordem: 'Mesmo valor em mais de uma nota: confira', mao: 'Escolhido por você' }

/** Lê os ZIPs do e-mail, mostra a prévia e cria uma pasta por paciente. */
export function NewProcess({ root, state, today, reference, changed }: { root?: Destination; state: FolderState; today: string; reference?: Reference; changed: () => void }) {
  const { busy, setBusy, problem, setProblem, run } = useRun()
  const [chosen, setChosen] = useState<Reference | undefined>(reference)
  const [invoices, setInvoices] = useState<File[]>([])
  const [slipFiles, setSlipFiles] = useState<File[]>([])
  const [sheets, setSheets] = useState<File[]>([])
  const [read, setRead] = useState<{ drafts: Draft[]; slips: Slip[]; ignored: string[] }>()
  const [known, setKnown] = useState<OpmeSupplier[]>([])
  const [names, setNames] = useState<Record<string, string>>({})
  const [done, setDone] = useState<Created>()
  const current = { year: Number(today.slice(0, 4)), month: Number(today.slice(5, 7)) }
  const target = chosen ?? current
  const drafts = read?.drafts ?? []
  const paged = usePaged(drafts)
  const included = drafts.filter(d => d.include)
  const blocked = included.filter(problemOf).length
  const byOrder = included.filter(d => d.level === 'ordem').length
  const loose = read ? read.slips.filter((_, i) => !included.some(d => d.slip === i)).length : 0

  useEffect(() => {
    const controller = new AbortController()
    readSuppliers(controller.signal).then(setKnown).catch(() => undefined)
    return () => controller.abort()
  }, [])

  // Fechar a aba no meio perde a conferência feita na prévia.
  const unsaved = !!busy || (!!read && !done)
  useEffect(() => {
    if (!unsaved) return
    const stay = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', stay)
    return () => window.removeEventListener('beforeunload', stay)
  }, [unsaved])

  const companies = useMemo(() => {
    const found = new Map<string, string>()
    for (const { invoice } of read?.drafts ?? []) if (invoice.cnpj && !found.has(invoice.cnpj)) found.set(invoice.cnpj, invoice.supplier ?? '')
    return [...found]
  }, [read])
  const saved = useMemo(() => ({ ...Object.fromEntries(known.map(s => [s.cnpj, s.name])), ...names }), [known, names])

  function patch(id: number, change: Partial<Draft>) {
    setRead(old => old && { ...old, drafts: old.drafts.map(d => d.id === id ? { ...d, ...change } : change.slip != null && change.slip >= 0 && d.slip === change.slip
      ? { ...d, slip: -1, level: undefined } : d) })
  }

  async function start() {
    setDone(undefined)
    await run('Abrindo os arquivos…', async signal => {
      const notes = await unpack(invoices), bills = await unpack(slipFiles)
      if (!notes.pdfs.length) throw new Error('Nenhum PDF de nota fiscal nos arquivos escolhidos.')
      const result = await analyze(notes.pdfs, bills.pdfs, signal, setBusy)
      setRead({ ...result, ignored: [...notes.ignored, ...bills.ignored] })
      paged.reset()
      // Sem mês escolhido, o da maioria dos procedimentos é a melhor sugestão.
      if (!chosen) {
        const votes = new Map<string, number>()
        for (const d of result.drafts) if (d.surgery) votes.set(d.surgery.slice(0, 7), (votes.get(d.surgery.slice(0, 7)) ?? 0) + 1)
        const top = [...votes].sort((a, b) => b[1] - a[1])[0]?.[0]
        if (top) setChosen({ year: Number(top.slice(0, 4)), month: Number(top.slice(5)) })
      }
    }, 600, 'Os arquivos não foram lidos. Confira a conexão e tente de novo.')
  }

  async function create() {
    if (!root || !read) return
    await run('Preparando as pastas…', async signal => {
      const result = await createFolders(root, { ...target, drafts: read.drafts, slips: read.slips, sheets, supplier: invoice => shortSupplier(invoice, saved) }, signal, setBusy)
      // O nome curto vale para os próximos meses; os dados para pagamento já guardados continuam.
      for (const [cnpj, name] of companies) {
        const short = shortSupplier({ cnpj, supplier: name } as Draft['invoice'], saved)
        const old = known.find(s => s.cnpj === cnpj)
        if (short.length > 1 && old?.name !== short) await saveSupplier({ cnpj, name: short, payment: old?.payment }, signal).catch(() => undefined)
      }
      setDone(result)
      changed()
    }, 1800, 'As pastas não foram gravadas até o fim. Crie de novo: o que já foi gravado não se repete.')
  }

  const years = [...new Set([current.year + 1, current.year, current.year - 1, target.year])].sort((a, b) => b - a)
  const month = '?mes=' + monthKey(target.year, target.month)
  return <div className="hd-page">
    <BackLink to={reference ? '?mes=' + monthKey(reference.year, reference.month) : '?'}>{reference ? monthLabel(reference.year, reference.month) : 'Todos os meses'}</BackLink>
    <FolderNotice state={state} purpose="As pastas dos pacientes são criadas dentro dela, em ano e mês." />
    <SectionPanel title="Arquivos recebidos" description="Os ZIPs do e-mail ou os PDFs já extraídos.">
      <div className="opme-body">
        <div className="opme-picks">
          <Pick label="Notas fiscais" hint="ZIP ou PDFs" files={invoices} disabled={!!busy} change={files => { setInvoices(files); setRead(undefined); setDone(undefined) }} accept=".zip,.pdf,application/zip,application/pdf" />
          <Pick label="Boletos" hint="ZIP ou PDFs, se vieram" files={slipFiles} disabled={!!busy} change={files => { setSlipFiles(files); setRead(undefined); setDone(undefined) }} accept=".zip,.pdf,application/zip,application/pdf" />
          <Pick label="Checklists digitalizados" hint="PDF único com todas as páginas, opcional" files={sheets} disabled={!!busy} change={setSheets} accept=".pdf,application/pdf" />
        </div>
        <Progress busy={read ? '' : busy} problem={read ? '' : problem} />
        <div className="opme-actions">
          <Button variant={read ? 'outline' : 'default'} disabled={!!busy || !invoices.length} onClick={() => void start()}><ScanSearch aria-hidden="true" />{read ? 'Ler de novo' : 'Ler arquivos'}</Button>
        </div>
      </div>
    </SectionPanel>

    {read && <SectionPanel className="hd-block" title="Conferir as pastas" description="Uma pasta por nota, com o dia do procedimento e o nome do paciente."
      action={<div className="opme-selects">
        <StockSelect label="Mês de referência" disabled={!!busy} value={String(target.month)} options={months.map((name, i) => ({ value: String(i + 1), label: name }))} onChange={v => setChosen({ ...target, month: Number(v) })} />
        <StockSelect label="Ano de referência" disabled={!!busy} value={String(target.year)} options={years.map(y => ({ value: String(y), label: String(y) }))} onChange={v => setChosen({ ...target, year: Number(v) })} />
      </div>}>
      <div className="opme-body" data-tight>
        {companies.length > 0 && <div className="opme-fields">{companies.map(([cnpj, name]) => <label key={cnpj}>Nome do fornecedor nos arquivos
          <Input autoComplete="off" spellCheck={false} maxLength={60} disabled={!!busy} value={saved[cnpj] ?? shortSupplier({ cnpj, supplier: name } as Draft['invoice'], {})} onChange={e => setNames(old => ({ ...old, [cnpj]: e.target.value }))} />
          <small>{name || 'CNPJ ' + cnpj}</small></label>)}</div>}
        {(byOrder > 0 || blocked > 0 || read.ignored.length > 0) && <Alert role="status"><TriangleAlert aria-hidden="true" />
          <AlertTitle>Confira antes de criar</AlertTitle>
          <AlertDescription>{[blocked > 0 && plural(blocked, 'nota sem paciente, dia ou número', 'notas sem paciente, dia ou número') + '.',
            byOrder > 0 && plural(byOrder, 'boleto foi vinculado', 'boletos foram vinculados') + ' pela ordem, porque há notas com o mesmo valor e vencimento.',
            read.ignored.length > 0 && 'Sem PDF para ler: ' + read.ignored.join(', ') + '.'].filter(Boolean).join(' ')}</AlertDescription></Alert>}
      </div>
      <ul className="opme-drafts" aria-label="Pastas a criar">{paged.rows.map(draft => <DraftRow key={draft.id} draft={draft} slips={read.slips} drafts={drafts} reference={target}
        disabled={!!busy} patch={change => patch(draft.id, change)} />)}</ul>
      <TableFooter total={drafts.length} noun={['nota', 'notas']} paged={paged} />
      <div className="opme-body">
        {done && <Alert role="status"><AlertTitle>{[done.created && plural(done.created, 'pasta criada', 'pastas criadas'), done.reused && plural(done.reused, 'pasta já existia e foi completada', 'pastas já existiam e foram completadas')]
          .filter(Boolean).join(' · ') || 'Nenhuma pasta nova'}</AlertTitle>
          <AlertDescription>{done.kept > 0 && <p>{plural(done.kept, 'boleto sem nota ficou', 'boletos sem nota ficaram')} em {months[target.month - 1]}, pasta BOLETOS.</p>}
            {done.failed.length > 0 && <ul className="opme-problems">{done.failed.map(f => <li key={f.label}><strong>{f.label}</strong> · {f.text}</li>)}</ul>}</AlertDescription></Alert>}
        <Progress busy={busy} problem={problem} note={!done && loose > 0 && plural(loose, 'boleto sem nota vai', 'boletos sem nota vão') + ' para a pasta BOLETOS do mês.'} />
        <div className="opme-actions">
          {done && <Button asChild><Link to={month}>Ver pastas do mês</Link></Button>}
          <Button variant={done ? 'outline' : 'default'} disabled={!!busy || !root || !included.length || blocked > 0} onClick={() => { setProblem(''); void create() }}>
            <FolderPlus aria-hidden="true" />{busy ? 'Criando…' : `Criar ${plural(included.length, 'pasta')}`}</Button>
        </div>
      </div>
    </SectionPanel>}
  </div>
}

function Pick({ label, hint, files, change, accept, disabled }: { label: string; hint: string; files: File[]; change: (files: File[]) => void; accept: string; disabled: boolean }) {
  const input = useRef<HTMLInputElement>(null)
  return <div className="opme-pick" role="group" aria-label={label}>
    <strong>{label}</strong>
    <small>{files.length === 1 ? files[0].name : files.length ? plural(files.length, 'arquivo') : hint}</small>
    <Button type="button" variant="outline" size="sm" disabled={disabled} onClick={() => input.current?.click()} aria-label={(files.length ? 'Trocar arquivos · ' : 'Escolher arquivos · ') + label}>
      <FileArchive aria-hidden="true" />{files.length ? 'Trocar arquivos' : 'Escolher arquivos'}</Button>
    <input ref={input} type="file" multiple accept={accept} className="sr-only" tabIndex={-1} aria-hidden="true"
      onChange={e => { const list = Array.from(e.target.files ?? []); e.target.value = ''; if (list.length) change(list) }} />
  </div>
}

function DraftRow({ draft, slips, drafts, reference, disabled, patch }: { draft: Draft; slips: Slip[]; drafts: Draft[]; reference: Reference; disabled: boolean; patch: (change: Partial<Draft>) => void }) {
  const issue = draft.include ? problemOf(draft) : undefined
  const other = !issue && draft.surgery && draft.surgery.slice(0, 7) !== monthKey(reference.year, reference.month)
  const slip = slips[draft.slip]
  const { invoice } = draft
  return <li className="opme-draft" data-off={!draft.include || undefined}>
    <label className="opme-check"><input type="checkbox" checked={draft.include} disabled={disabled} onChange={e => patch({ include: e.target.checked })} />
      <span><strong>NF {draft.number || '—'}</strong><small>{[invoice.supplier, invoice.total != null && money(invoice.total)].filter(Boolean).join(' · ') || draft.file.name}</small></span></label>
    <label className="opme-field">Paciente<Input autoComplete="off" spellCheck={false} maxLength={100} disabled={disabled || !draft.include} value={draft.patient} aria-invalid={(draft.include && !draft.patient.trim()) || undefined}
      onChange={e => patch({ patient: e.target.value.toUpperCase() })} /></label>
    <label className="opme-field">Dia do procedimento<Input type="date" disabled={disabled || !draft.include} value={draft.surgery} aria-invalid={(draft.include && !draft.surgery) || undefined}
      onChange={e => patch({ surgery: e.target.value })} /></label>
    <div className="opme-field"><label htmlFor={'boleto-' + draft.id}>Boleto</label>
      <select id={'boleto-' + draft.id} disabled={disabled || !draft.include} value={draft.slip} onChange={e => patch({ slip: Number(e.target.value), level: Number(e.target.value) < 0 ? undefined : 'mao' })}>
        <option value={-1}>Sem boleto</option>
        {slips.map(({ data, file }, i) => { const owner = drafts.find(d => d.slip === i && d.id !== draft.id)
          return <option key={i} value={i}>{[money(data.amount, 'Valor não lido'), data.due && 'vence ' + date(data.due), data.document ?? file.name, owner && 'na NF ' + owner.number].filter(Boolean).join(' · ')}</option> })}
      </select>
      {slip && draft.level && <small data-warning={draft.level === 'ordem' || undefined}>{levels[draft.level]}</small>}
    </div>
    <div className="opme-links"><OpenFile file={draft.file}>Ver nota</OpenFile>{slip && <OpenFile file={slip.file}>Ver boleto</OpenFile>}</div>
    {(issue || other || invoice.warning) && <p className="opme-note" data-warning={!!issue || undefined}><TriangleAlert size={14} aria-hidden="true" />
      {issue ?? (other ? 'O procedimento é de outro mês. Confira o mês de referência.' : invoice.warning)}</p>}
  </li>
}
