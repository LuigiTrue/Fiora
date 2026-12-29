import { useSearchParams } from 'react-router-dom'
import { brasiliaDay } from '@/features/imports/model'
import { MonthsView } from './MonthsView'
import { MonthView } from './MonthView'
import { NewProcess } from './NewProcess'
import { ProcessView } from './ProcessView'
import { monthParam } from './names'
import { useFolder } from './useFolder'
import { useYear } from './useYear'
import '@/features/home-dashboard/home.css'
import '@/features/stock/stock.css'
import './opme.css'

/**
 * OPME: meses → pastas do mês → processo do paciente. O endereço guarda onde a pessoa está (`?mes=2026-10&pasta=…`);
 * a pasta vai por um código, sem o nome do paciente.
 */
export default function OpmePage({ username }: { username: string }) {
  const [params] = useSearchParams()
  const today = brasiliaDay()
  const reference = monthParam(params.get('mes'))
  const asked = Number(params.get('ano'))
  const year = reference?.year ?? (asked >= 2000 && asked <= 2100 ? asked : Number(today.slice(0, 4)))
  const folder = useFolder(username, 'opme')
  const patient = params.get('pasta')
  const creating = params.has('novo')
  const root = folder.access === 'pronta' ? folder.folder : undefined
  const data = useYear(root, year, [params.get('mes'), patient, creating].join('|'))
  if (creating) return <NewProcess root={root} state={folder} today={today} reference={reference} changed={data.reload} />
  if (reference && patient) return <ProcessView key={patient} username={username} state={folder} root={root} data={data} id={patient} {...reference} />
  if (reference) return <MonthView state={folder} data={data} {...reference} />
  return <MonthsView state={folder} data={data} year={year} today={today} />
}
