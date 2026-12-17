import { useEffect, useRef } from 'react'
import { Tabs } from 'radix-ui'
import './page-tabs.css'

type PageTabListProps = {
  label: string
  tabs: readonly { id: string; label: string }[]
}

export function PageTabList({ label, tabs }: PageTabListProps) {
  const list = useRef<HTMLDivElement>(null)
  // No celular a lista rola de lado: a aba ativa (vinda do endereço, por exemplo) fica sempre à vista. Só a lista rola, a página não.
  useEffect(() => {
    const element = list.current
    const active = element?.querySelector<HTMLElement>('[role=tab][aria-selected=true]')
    if (!element || !active || element.scrollWidth <= element.clientWidth) return
    const box = element.getBoundingClientRect(), tab = active.getBoundingClientRect()
    if (tab.left < box.left) element.scrollLeft += tab.left - box.left - 8
    else if (tab.right > box.right) element.scrollLeft += tab.right - box.right + 8
  })
  return <Tabs.List ref={list} className="fv-page-tabs operational-tabs" aria-label={label}>
    {tabs.map(tab => <Tabs.Trigger key={tab.id} value={tab.id}>{tab.label}</Tabs.Trigger>)}
  </Tabs.List>
}
