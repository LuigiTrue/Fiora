import { useEffect, useRef } from 'react'
import './LogisticsFlow.css'

function StorageBay({ x, y, vacant }: { x: number; y: number; vacant: number }) {
  return <g transform={`translate(${x} ${y})`}>
    <rect className="logistics-flow__shelf" width="128" height="38" rx="6" />
    {[0, 1, 2, 3].map(slot => slot !== vacant && (
      <rect className="logistics-flow__stock" key={slot} x={8 + 30 * slot} y="8" width="22" height="22" rx="3" />
    ))}
  </g>
}

export function LogisticsFlow({ disableAnimations = false }: { disableAnimations?: boolean }) {
  const stageRef = useRef<SVGSVGElement>(null)

  useEffect(() => {
    const stage = stageRef.current
    if (!stage || disableAnimations || typeof IntersectionObserver === 'undefined') return

    let inView = false
    function syncPlayback() {
      stage?.toggleAttribute('data-playing', inView && !document.hidden)
    }
    const observer = new IntersectionObserver(([entry]) => {
      inView = entry.isIntersecting
      syncPlayback()
    })
    observer.observe(stage)
    document.addEventListener('visibilitychange', syncPlayback)
    return () => {
      observer.disconnect()
      document.removeEventListener('visibilitychange', syncPlayback)
      stage.removeAttribute('data-playing')
    }
  }, [disableAnimations])

  return <div className="logistics-flow" aria-hidden="true">
    <svg ref={stageRef} className="logistics-flow__stage" viewBox="0 0 360 140" focusable="false" data-static={disableAnimations || undefined}>
      <path className="logistics-flow__route" d="M0 70H360 M93 36V70 M123 70V104 M237 36V70 M267 70V104" />
      <StorageBay x={14} y={17} vacant={2} />
      <StorageBay x={14} y={85} vacant={3} />
      <StorageBay x={218} y={17} vacant={0} />
      <StorageBay x={218} y={85} vacant={1} />
      <g className="logistics-flow__nodes">
        <circle cx="14" cy="70" r="2.5" /><circle cx="346" cy="70" r="2.5" />
      </g>
      <rect className="logistics-flow__cargo" x="82" y="25" width="22" height="22" rx="3" />
      <rect className="logistics-flow__cargo logistics-flow__cargo--return" x="226" y="25" width="22" height="22" rx="3" />
    </svg>
  </div>
}
