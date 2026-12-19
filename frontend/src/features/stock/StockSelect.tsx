import { Select } from 'radix-ui'
import { Check, ChevronDown } from 'lucide-react'

type Props = {
  label: string
  value: string
  onChange: (value: string) => void
  options: { value: string; label: string }[]
  disabled?: boolean
}

export function StockSelect({ label, value, onChange, options, disabled }: Props) {
  // Radix reserves the empty string for its placeholder. Prefixing also keeps real codes distinct.
  return <Select.Root value={'v:' + value} onValueChange={v => onChange(v.slice(2))} disabled={disabled}>
    <Select.Trigger className="stk-select" aria-label={label}><Select.Value /><Select.Icon><ChevronDown size={15} /></Select.Icon></Select.Trigger>
    <Select.Portal><Select.Content className="stk-options" position="popper" sideOffset={5} collisionPadding={12}>
      <Select.Viewport>{options.map(option => <Select.Item className="stk-option" key={option.value} value={'v:' + option.value}>
        <Select.ItemText>{option.label}</Select.ItemText><Select.ItemIndicator><Check size={15} /></Select.ItemIndicator>
      </Select.Item>)}</Select.Viewport>
    </Select.Content></Select.Portal>
  </Select.Root>
}
