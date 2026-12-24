import { useEffect, useRef } from 'react'
import type { Session } from '@/api/client'
import { canCapture } from '@/modules'
import DocumentSettings from './DocumentSettings'
import DriveSettings from './DriveSettings'
import FolderSettings from './FolderSettings'
import TrelloSettings from './TrelloSettings'

/** Pastas, assinatura, Trello e Google Drive. `focus` leva à conexão pedida, como na volta da autorização do Google. */
export default function IntegrationSettings({ user, focus }: { user: Session; focus?: string }) {
  const admin = user.roles.includes('Admin')
  const asked = useRef<HTMLDivElement>(null)
  useEffect(() => { asked.current?.scrollIntoView() }, [])
  const at = (id: string) => focus === id ? asked : undefined
  return <div className="cfg-integrations">
    {canCapture(user.roles) && <div ref={at('documents')}><FolderSettings username={user.username} /></div>}
    {admin && <><DocumentSettings /><div ref={at('trello')}><TrelloSettings /></div><div ref={at('drive')}><DriveSettings /></div></>}
  </div>
}
