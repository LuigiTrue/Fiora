import { useState } from 'react'
import type { StockSite } from '@/api/productSettings'
import { matches, SearchField } from './SettingsParts'

const supply = ['997', '998', '1059']
export type StockOption = { code: string; name: string; supply: boolean; inactive: boolean }

/**
 * Os estoques ativos liberados para o usuário. Com `create` (administrador), entram também os de reposição, criados no primeiro vínculo,
 * e os vínculos já salvos em estoques desativados. A ordem fica fixa enquanto o painel está aberto:
 * vinculados primeiro, depois 997, 998 e 1059, e o restante por nome.
 */
export function stockOptions(sites: StockSite[], linked: string[], create: boolean): StockOption[] {
  const options = new Map<string, StockOption>()
  for (const site of sites)
    options.set(site.code, { code: site.code, name: site.name, supply: supply.includes(site.code), inactive: false })
  if (create) for (const code of supply)
    if (!options.has(code)) options.set(code, { code, name: `Estoque ${code}`, supply: true, inactive: false })
  for (const code of linked)
    if (!options.has(code)) options.set(code, { code, name: `Estoque ${code}`, supply: supply.includes(code), inactive: true })
  const rank = (o: StockOption) => linked.includes(o.code) ? linked.indexOf(o.code) - linked.length : o.supply ? supply.indexOf(o.code) : supply.length
  return [...options.values()].sort((a, b) => rank(a) - rank(b) || a.name.localeCompare(b.name, 'pt-BR') || a.code.localeCompare(b.code))
}

/** Lista de estoques do produto: marcar vincula, desmarcar desfaz o vínculo. */
export function StockLinkField({ options, linked, home, toggle }: {
  options: StockOption[]; linked: string[]; home: string; toggle: (code: string, checked: boolean) => void
}) {
  const [query, setQuery] = useState('')
  const visible = options.filter(o => matches(query, o.name, o.code))
  return <div className="cfg-stocks">
    <div className="cfg-stocks-head">
      {options.length > 8 && <SearchField label="Filtrar estoques por nome ou código" value={query} change={setQuery} />}
      <p className="cfg-meta" role="status">{linked.length === 0 ? 'Nenhum estoque vinculado' : `${linked.length} de ${options.length} ${options.length === 1 ? 'estoque vinculado' : 'estoques vinculados'}`}</p>
    </div>
    {visible.length > 0 ? <ul className="cfg-stock-list" aria-label="Estoques do produto">{visible.map(o =>
      <li key={o.code}><label className="cfg-check"><input type="checkbox" checked={linked.includes(o.code)} onChange={e => toggle(o.code, e.target.checked)} />
        <span><span className="cfg-stock-name">{o.name}</span><small>{[o.code, o.code === home && 'padrão', o.supply && 'reposição', o.inactive && 'desativado'].filter(Boolean).join(' · ')}</small></span>
      </label></li>)}</ul> :
      <p className="cfg-meta">Nenhum estoque com esse nome ou código. <button type="button" className="cfg-text-button" onClick={() => setQuery('')}>Limpar filtro</button></p>}
  </div>
}
