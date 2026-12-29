import { capturePath, deliveriesPath, opmePath, trackingPath } from '@/modules'
import { ListChecks, ScanBarcode, Boxes, ChartNoAxesCombined, FolderKanban, PackageCheck, PackagePlus, Settings2, ShoppingCart, Truck } from 'lucide-react'
export const moduleIcons = {
  '/Estoque/Itens': Boxes, '/StockAnalysis': ChartNoAxesCombined, '/DataUpdates': PackageCheck,
  [capturePath]: ScanBarcode, [opmePath]: FolderKanban, [trackingPath]: ListChecks,
  '/PedidoCompras': ShoppingCart, [deliveriesPath]: Truck, '/Reposicao': PackagePlus, '/Configuracoes': Settings2,
}
