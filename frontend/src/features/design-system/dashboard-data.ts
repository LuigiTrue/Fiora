// Solicitações e unidades atendidas fictícias por mês e setor, na ordem abaixo.
export const sectors = ['Farmácia', 'UTI', 'Cirurgia', 'Clínica']
export const months = [
  { label: 'Jan', requested: [32, 21, 26, 18], filled: [30, 18, 22, 17] },
  { label: 'Fev', requested: [38, 23, 29, 16], filled: [34, 22, 24, 15] },
  { label: 'Mar', requested: [35, 29, 31, 19], filled: [32, 24, 29, 16] },
  { label: 'Abr', requested: [44, 27, 34, 20], filled: [42, 25, 32, 19] },
  { label: 'Mai', requested: [40, 33, 32, 23], filled: [38, 28, 31, 20] },
  { label: 'Jun', requested: [48, 36, 37, 25], filled: [45, 34, 36, 24] },
]
export const sum = (values: number[]) => values.reduce((total, value) => total + value, 0)
export type ChartPoint = { label: string; value: number }
