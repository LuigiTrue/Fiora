import { Search } from 'lucide-react'
import { Input } from '@/components/ui/input'

export function ProductSearch({ value, onChange }: { value: string; onChange: (query: string) => void }) {
  return <label className="stk-search nf-search">
    <Search size={16} aria-hidden="true" />
    <Input type="search" aria-label="Pesquisar produto por nome ou código" placeholder="Pesquisar por nome ou código"
      value={value} onKeyDown={event => { if (event.key === 'Enter') event.preventDefault() }} onChange={event => onChange(event.target.value)} />
  </label>
}
