import { capturePath, trackingPath } from '@/modules'
import { ListChecks, ScanBarcode, Boxes, ChartNoAxesCombined, PackageCheck, PackagePlus, Settings2, ShoppingCart } from 'lucide-react'
export const moduleIcons = {
  '/Estoque/Itens': Boxes, '/StockAnalysis': ChartNoAxesCombined, '/DataUpdates': PackageCheck,
  [capturePath]: ScanBarcode, [trackingPath]: ListChecks,
  '/PedidoCompras': ShoppingCart, '/Reposicao': PackagePlus, '/Configuracoes': Settings2,
}
