import Particles from '@/components/effects/Particles'
import palette from './palette.json'

const loginColors = [palette.secondary, palette.accent, palette.neutral]

const sidebarColors = [palette.accent, palette.neutral, palette.base]

export function BrandParticles({ surface, paused = false }: { surface: 'login' | 'sidebar'; paused?: boolean }) {
  const sidebar = surface === 'sidebar'
  return <Particles
    className={'fv-brand-particles ' + (sidebar ? 'fv-side-particles' : 'fv-login-particles')}
    particleColors={sidebar ? sidebarColors : loginColors}
    particleCount={sidebar ? 320 : 260}
    particleSpread={10}
    speed={sidebar ? 0.055 : 0.1}
    particleBaseSize={sidebar ? 105 : 140}
    pixelRatio={sidebar ? 1 : undefined}
    glow={sidebar ? 1.5 : 0.9}
    twinkle={0.3}
    sizeRandomness={0.85}
    depthOfField={1.1}
    moveParticlesOnHover={false}
    clickBurst={false}
    connections={false}
    intro={!sidebar}
    paused={paused}
  />
}
