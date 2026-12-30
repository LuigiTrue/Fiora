import { useCallback, useEffect, useRef, useState } from 'react'
import { readInvoices, saveProcess, suppliers, trace, type OpmeInvoice, type OpmeKind, type OpmeProcess, type OpmeSave, type OpmeSupplier } from '@/api/opme'
import { supplierName } from '@/features/capture/documents'
import type { Destination } from '@/features/capture/destination'
import { archiveFile, patientDirectory, patientFiles, saveDocument, type LocalFile, type MonthDir } from './folders'
import { documentName, patientOf, plain } from './names'
import { originals, type Row } from './rows'
import { attachPending } from './sync'

type Dir = FileSystemDirectoryHandle
export type Opened = { dir?: Dir; month?: MonthDir; files: LocalFile[] }
/** Dados da pasta aberta, da nota e do registro, com a gravação dos documentos em um lugar só. */
export function useProcess({ root, year, month, row }: { root?: Destination; year: number; month: number; row: Row }) {
  const [opened, setOpened] = useState<Opened>()
  const [process, setProcess] = useState(row.process)
  const [invoice, setInvoice] = useState<OpmeInvoice>()
  const [source, setSource] = useState<string>()
  const [reading, setReading] = useState(true)
  const [problem, setProblem] = useState('')
  const [typedKey, setTypedKey] = useState('')
  const [short, setShort] = useState<string>()
  const [known, setKnown] = useState<OpmeSupplier[]>([])
  const [notices, setNotices] = useState<string[]>()
  const [elsewhere, setElsewhere] = useState<OpmeProcess>()
  const [attempt, setAttempt] = useState(0)
  const latest = useRef(process)
  latest.current = process

  // A pasta e a nota são lidas uma vez; depois disso, só o que muda é relido.
  useEffect(() => {
    const controller = new AbortController()
    const { signal } = controller
    setReading(true)
    setProblem('')
    void suppliers(signal).then(setKnown).catch(() => undefined)
    async function load() {
      const found = root && await patientDirectory(root, year, month, row.folder)
      const files = found ? await patientFiles(found.dir) : []
      signal.throwIfAborted()
      setOpened({ dir: found?.dir, month: found?.month, files })
      const saved = latest.current?.documents.find(d => d.kind === 'nota')?.name
      const file = originals(files, latest.current)[0] ?? files.find(f => saved && plain(f.name) === plain(saved)) ?? files.find(f => f.kind === 'nota')
      if (!file) return
      setSource(file.name)
      const [read] = await readInvoices([file.file], signal)
      signal.throwIfAborted()
      setInvoice(read)
    }
    load().catch(error => { if (!signal.aborted) setProblem(error instanceof Error && error.message ? error.message : 'A pasta não abriu. Confira a permissão e tente de novo.') })
      .finally(() => { if (!signal.aborted) setReading(false) })
    return () => controller.abort()
  }, [root, year, month, row.folder, attempt])

  const key = process?.key ?? invoice?.key ?? (/^[0-9]{44}$/.test(typedKey) ? typedKey : undefined)
  const cnpj = process?.cnpj ?? invoice?.cnpj ?? key?.slice(6, 20)
  const number = process?.number ?? invoice?.number ?? (key ? String(Number(key.slice(25, 34))) : undefined)
  const company = known.find(s => s.cnpj === cnpj)
  const supplier = short ?? process?.supplier ?? supplierName(company?.name ?? invoice?.supplier ?? '')
  const { patient, day } = patientOf(row.folder)

  // Nota nova nesta pasta: avise se o Fiora já conhece esta NF antes de começar.
  useEffect(() => {
    if (!key || process) return
    const controller = new AbortController()
    trace(key, controller.signal).then(found => {
      if (controller.signal.aborted) return
      setElsewhere(found.process)
      setNotices(found.notices)
    }).catch(() => { if (!controller.signal.aborted) setNotices([]) })
    return () => controller.abort()
  }, [key, process])

  const base = useCallback((): OpmeSave => {
    if (!key) throw new Error('Informe a chave de acesso da nota na etapa Nota fiscal.')
    if (supplier.trim().length < 2) throw new Error('Informe o nome do fornecedor na etapa Nota fiscal.')
    const due = invoice?.parts.length === 1 ? invoice.parts[0].due : undefined
    return { key, year, month, folder: row.folder, patient, supplier: supplier.trim(), surgery: invoice?.surgery, issued: invoice?.issued, total: invoice?.total,
      ...(latest.current?.due ? {} : { due }) }
  }, [key, supplier, invoice, year, month, row.folder, patient])

  /** Registra o andamento. O primeiro registro tira a pasta de "Não iniciado". */
  const save = useCallback(async (patch: Partial<OpmeSave>, signal?: AbortSignal) => {
    const next = await saveProcess({ ...base(), ...patch }, signal)
    setProcess(next)
    latest.current = next
    return next
  }, [base])

  /** Relê o andamento, calculado no servidor a partir dos envios registrados. */
  const track = useCallback(async () => {
    const found = key ? await trace(key).catch(() => undefined) : undefined
    if (found?.process) { setProcess(found.process); latest.current = found.process }
  }, [key])

  const refresh = useCallback(async () => {
    if (!opened?.dir) return []
    const files = await patientFiles(opened.dir)
    setOpened(old => old && { ...old, files })
    return files
  }, [opened?.dir])

  /** Nome do documento na pasta: a nota começa com "NF <número>"; os demais, com "<fornecedor> <NF>". */
  const nameOf = (kind: OpmeKind) => documentName(kind, supplier || 'FORNECEDOR', number ?? '', patient)

  /** Grava o PDF na pasta, registra e, com o cartão já criado, anexa. Sem `data`, usa o arquivo que já está na pasta. */
  async function store(kind: OpmeKind, name: string, data: Uint8Array<ArrayBuffer> | undefined, patch: Partial<OpmeSave>, signal: AbortSignal, progress: (text: string) => void) {
    if (!opened?.dir) throw new Error('A pasta do paciente não está aberta. Autorize a pasta do OPME e tente de novo.')
    base()
    if (data) { progress('Gravando na pasta do paciente…'); await saveDocument(opened.dir, name, data, signal); await refresh() }
    progress('Registrando o documento…')
    const prior = latest.current?.documents.find(d => d.kind === kind)?.name
    let next = await save({ ...patch, files: [{ kind, name }] }, signal)
    // Nota refeita com outro nome: a versão antiga já tem atestos e não pode voltar como PDF original.
    if (kind === 'nota' && data && prior && plain(prior) !== plain(name)) {
      const old = (await patientFiles(opened.dir)).find(f => plain(f.name) === plain(prior))
      if (old) { await archiveFile(opened.dir, old.name, signal); await refresh() }
    }
    if (!next.card) return
    progress('Anexando ao cartão…')
    // Regravado com o mesmo nome, o documento consta como anexado, mas o cartão ainda tem a versão antiga.
    const result = await attachPending(next, opened.dir, signal, undefined, data ? kind : undefined)
    next = result.process
    setProcess(next)
    if (result.problems.length) throw new Error('O documento está na pasta, mas falta no cartão. ' + result.problems[0])
  }

  return { opened, process, setProcess, invoice, source, reading, problem, retry: () => setAttempt(n => n + 1), key, typedKey, setTypedKey, cnpj, number, supplier, setSupplier: setShort,
    company, setKnown, patient, day, notices, elsewhere, save, track, refresh, nameOf, store }
}
export type ProcessState = ReturnType<typeof useProcess>
