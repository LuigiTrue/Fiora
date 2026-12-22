import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'
import { useNavigate } from 'react-router-dom'
import { LoaderCircle, Search } from 'lucide-react'
import { searchProducts, type ProductHit } from '@/api/products'
import { Input } from '@/components/ui/input'
import { useProductHref } from '@/lib/useProductHref'
import { Unit } from '@/components/shared/Quantity'
import './product-search.css'

type Result = { term: string; hits?: ProductHit[]; error?: boolean }

/**
 * Busca de produto (combobox): código com ou sem zeros à esquerda, ou palavras do nome. Setas escolhem, Enter abre, Escape fecha.
 * Sem `onPick`, abrir leva à ficha; com `onPick`, a escolha volta para quem chamou (vínculo manual na família).
 */
export function ProductSearch({ label = 'Buscar produto pelo código ou nome', onPick, exclude = [], autoFocus = false, className = '' }: {
  label?: string
  onPick?: (hit: ProductHit) => void
  /** Códigos que não aparecem na lista (os produtos que já estão na família). */
  exclude?: string[]
  autoFocus?: boolean
  className?: string
}) {
  const navigate = useNavigate()
  const productHref = useProductHref()
  const id = useId()
  const input = useRef<HTMLInputElement>(null)
  const [term, setTerm] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(-1)
  const [result, setResult] = useState<Result>()
  const query = term.trim()
  const ready = query.length >= 2
  useEffect(() => {
    if (!ready) return
    const controller = new AbortController()
    // Espera a digitação parar antes de consultar; a consulta anterior é cancelada.
    const timer = window.setTimeout(() => searchProducts(query, controller.signal)
      .then(hits => setResult({ term: query, hits }))
      .catch(() => { if (!controller.signal.aborted) setResult({ term: query, error: true }) }), 250)
    return () => { window.clearTimeout(timer); controller.abort() }
  }, [query, ready])
  const current = result?.term === query ? result : undefined
  const hits = (current?.hits ?? []).filter(h => !exclude.includes(h.code))
  const busy = ready && !current
  const expanded = open && ready
  const certain = hits.find(h => h.code === query) ?? (hits.length === 1 ? hits[0] : undefined)
  // Enter antes de a lista chegar: fica guardado e abre assim que ela chega, se só um produto servir.
  const early = useRef('')
  useEffect(() => {
    if (!current || early.current !== query) return
    early.current = ''
    if (certain) choose(certain)
  })
  function choose(hit: ProductHit) {
    setOpen(false)
    setActive(-1)
    if (onPick) {
      onPick(hit)
      setTerm('')
    } else navigate(productHref(hit.code))
  }
  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault()
      setOpen(true)
      if (!hits.length) return
      const delta = event.key === 'ArrowDown' ? 1 : -1
      setActive(i => (i + delta + hits.length) % hits.length)
    } else if (event.key === 'Enter') {
      const hit = hits[active] ?? certain
      if (hit) {
        event.preventDefault()
        choose(hit)
      } else if (!onPick && /^\d+$/.test(query)) {
        // Código completo digitado antes de a lista chegar: abre direto; a ficha avisa se o código não existir.
        event.preventDefault()
        navigate(productHref(query))
      } else if (busy) {
        event.preventDefault()
        early.current = query
      }
    } else if (event.key === 'Escape') {
      if (expanded) {
        event.preventDefault()
        setOpen(false)
        setActive(-1)
      } else if (term) {
        event.preventDefault()
        setTerm('')
      }
    }
  }
  const status = !ready ? '' : busy ? 'Buscando produtos…' : current?.error ? 'A busca não respondeu.'
    : hits.length ? `${hits.length} ${hits.length === 1 ? 'produto encontrado' : 'produtos encontrados'}. Use as setas para escolher.` : 'Nenhum produto encontrado.'
  return <div className={'pd-search ' + className} onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false) }}>
    <label className="stk-search">
      {busy ? <LoaderCircle size={16} className="pd-spin" aria-hidden="true" /> : <Search size={16} aria-hidden="true" />}
      <Input ref={input} type="search" role="combobox" aria-label={label} placeholder={label} value={term} autoFocus={autoFocus}
        aria-expanded={expanded} aria-controls={expanded && hits.length ? id : undefined} aria-autocomplete="list" autoComplete="off" spellCheck={false}
        aria-activedescendant={expanded && hits[active] ? `${id}-${active}` : undefined}
        onChange={e => { early.current = ''; setTerm(e.target.value); setOpen(true); setActive(-1) }} onFocus={() => setOpen(true)} onKeyDown={onKeyDown} />
    </label>
    <span className="sr-only" role="status">{expanded ? status : ''}</span>
    {expanded && <div className="pd-search-popup">
      {hits.length > 0 && <ul id={id} role="listbox" aria-label="Produtos encontrados">
        {hits.map((hit, i) => <li key={hit.code} id={`${id}-${i}`} role="option" aria-selected={i === active}
          onPointerDown={e => e.preventDefault()} onClick={() => choose(hit)} onPointerMove={() => setActive(i)}>
          <span className="pd-hit-name">{hit.name}</span>
          <span className="pd-hit-meta">
            <span>{hit.code} · <Unit unit={hit.unit} /></span>
            {hit.masterCode && <span>Filho de {hit.masterCode} · {hit.masterName}</span>}
            {!hit.active && <span className="stk-tag">Inativo</span>}
          </span>
        </li>)}
      </ul>}
      {!hits.length && <p className="pd-search-note">{busy ? 'Buscando…'
        : current?.error ? 'Aiiiim luiginho… a busca não respondeu. Apaga uma letra e tenta de novo.'
          : `Nenhum produto com “${query}”. Confere o código ou tenta outra palavra do nome.`}</p>}
    </div>}
  </div>
}
