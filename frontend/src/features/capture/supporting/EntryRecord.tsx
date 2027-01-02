import { Input } from '@/components/ui/input'
import type { EntryAnalysis, InvoiceEntry } from '@/api/supporting'

/** Dados da entrada no Soul MV. `solicitations` é o texto digitado: uma SC ou mais, separadas por vírgula. */
export type EntryForm = { entryCode: string; solicitations: string; without: boolean; registeredBy: string }
export const blankEntry: EntryForm = { entryCode: '', solicitations: '', without: false, registeredBy: '' }

export const fromReceipt = (a: EntryAnalysis): EntryForm =>
  ({ entryCode: a.entryCode ?? '', solicitations: a.solicitations.join(', '), without: false, registeredBy: a.registeredBy ?? '' })
export const fromStored = (e: InvoiceEntry): EntryForm =>
  ({ entryCode: e.entryCode ?? '', solicitations: e.solicitations.join(', '), without: e.withoutSolicitation, registeredBy: e.registeredBy ?? '' })

const numbers = (text: string) => text.split(/[^0-9]+/).filter(Boolean)
/** A SC é obrigatória: ou ela, ou a escolha de entrada sem solicitação. */
export const answered = (form: EntryForm) => form.without || numbers(form.solicitations).length > 0
export const toInput = (key: string, form: EntryForm) => ({ key, solicitations: form.without ? [] : numbers(form.solicitations), withoutSolicitation: form.without,
  entryCode: form.entryCode.trim() || null, registeredBy: form.registeredBy.trim() || null })

/** Campos da entrada, já preenchidos com o que foi lido do comprovante. O que não foi lido fica para a pessoa copiar. */
export function EntryFields({ form, change, invalid, disabled }: { form: EntryForm; change: (form: EntryForm) => void; invalid: boolean; disabled: boolean }) {
  const set = (patch: Partial<EntryForm>) => change({ ...form, ...patch })
  const missing = invalid && !answered(form)
  return <fieldset className="sd-entry" disabled={disabled}>
    <legend>Entrada no Soul MV</legend>
    <label>Código da SC<Input id="sd-entry-sc" value={form.solicitations} maxLength={120} required={!form.without} disabled={form.without}
      aria-invalid={missing || undefined} aria-describedby={missing ? 'sd-entry-error' : 'sd-entry-help'} placeholder={form.without ? 'Sem solicitação' : 'Como está no comprovante'}
      onChange={e => set({ solicitations: e.target.value.replace(/[^0-9,; ]/g, '') })} />
      {missing ? <small id="sd-entry-error" role="alert" className="sd-warning">Informe a SC ou marque entrada sem solicitação de compras.</small>
        : <small id="sd-entry-help">Mais de uma? Separe por vírgula.</small>}</label>
    <label>Código da entrada<Input value={form.entryCode} maxLength={20} placeholder="Como está no comprovante" onChange={e => set({ entryCode: e.target.value })} /></label>
    <label>Registrada por<Input value={form.registeredBy} maxLength={120} autoComplete="off" spellCheck={false} placeholder="Usuário do Soul MV" onChange={e => set({ registeredBy: e.target.value })} /></label>
    <label className="sd-entry-without"><input type="checkbox" checked={form.without} onChange={e => set({ without: e.target.checked })} />Entrada sem solicitação de compras</label>
  </fieldset>
}
