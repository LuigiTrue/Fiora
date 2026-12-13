import brand from './palette.json'

export const identity = {
  name: 'Fiora',
  descriptor: 'Inteligência Logística Hospitalar',
  slogan: 'Precisão em cada operação.',
}

export function initializeAppearance() {
  for (const [name, color] of Object.entries(brand)) {
    document.documentElement.style.setProperty('--brand-' + name, color)
  }
}
