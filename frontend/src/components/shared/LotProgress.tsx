import { Progress } from 'radix-ui'

export function LotProgress({ label, value }: { label: string; value: number }) {
  return <>
    <div className="progress-label"><strong>{label}</strong><span>{value}%</span></div>
    <Progress.Root value={value} max={100} aria-label={label} className="lab-progress">
      <Progress.Indicator style={{ transform: 'scaleX(' + value / 100 + ')' }} />
    </Progress.Root>
  </>
}
