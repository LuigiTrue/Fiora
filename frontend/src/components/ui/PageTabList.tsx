import { Tabs } from 'radix-ui'
import './page-tabs.css'

type PageTabListProps = {
  label: string
  tabs: readonly { id: string; label: string }[]
}

export function PageTabList({ label, tabs }: PageTabListProps) {
  return <Tabs.List className="fv-page-tabs operational-tabs" aria-label={label}>
    {tabs.map(tab => <Tabs.Trigger key={tab.id} value={tab.id}>{tab.label}</Tabs.Trigger>)}
  </Tabs.List>
}
