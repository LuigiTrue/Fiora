import { capturePath, deliveriesPath, trackingPath } from '@/modules'
import { ListChecks, ScanBarcode, Boxes, ChartNoAxesCombined, PackageCheck, PackagePlus, Settings2, ShoppingCart, Truck } from 'lucide-react'
export const moduleIcons = {
  '/Estoque/Itens': Boxes, '/StockAnalysis': ChartNoAxesCombined, '/DataUpdates': PackageCheck,
  [capturePath]: ScanBarcode, [trackingPath]: ListChecks,
  '/PedidoCompras': ShoppingCart, [deliveriesPath]: Truck, '/Reposicao': PackagePlus, '/Configuracoes': Settings2,
}
