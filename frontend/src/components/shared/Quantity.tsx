import { amount, exact, rate as rateText } from '@/lib/format'
import { unitInfo } from '@/lib/units'
import './quantity.css'

/** Sigla da unidade com a descrição em tooltip. Unidade sem mapa aparece como veio. */
export function Unit({ unit }: { unit?: string | null }) {
  const text = unit?.trim()
  if (!text) return null
  const info = unitInfo(text)
  return info ? <abbr className="unit" title={info.name}>{info.sigla}</abbr> : <span className="unit">{text}</span>
}

type Props = { value: number | null | undefined; unit?: string | null; empty?: string }

/** Número arredondado para leitura; o valor completo fica no `title` quando o arredondamento esconde alguma casa. */
function Rounded({ text, value }: { text: string; value: number }) {
  const whole = exact(value)
  return whole === text ? <>{text}</> : <span title={whole}>{text}</span>
}

const absent = (value: number | null | undefined): value is null | undefined => value == null || !isFinite(value)

/** Quantidade com a unidade: "1.250 CP". */
export function Quantity({ value, unit, empty = 'Sem registro' }: Props) {
  if (absent(value)) return <>{empty}</>
  return <span className="qty"><Rounded text={amount(value, unit)} value={value} />{unit?.trim() && <> <Unit unit={unit} /></>}</span>
}

/** Média por dia ou por mês com a unidade: "12,4 CP". */
export function Rate({ value, unit, empty = 'Sem consumo' }: Props) {
  if (absent(value)) return <>{empty}</>
  return <span className="qty"><Rounded text={rateText(value)} value={value} />{unit?.trim() && <> <Unit unit={unit} /></>}</span>
}
