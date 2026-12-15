import brand from './palette.json'

export const identity = {
  name: 'Fiora',
  descriptor: 'Almoxarifado sem sanhaço',
  slogan: 'A contagem bate. A nota chega. A enfermagem reclama mesmo assim.',
}

export function initializeAppearance() {
  for (const [name, color] of Object.entries(brand)) {
    document.documentElement.style.setProperty('--brand-' + name, color)
  }
}
