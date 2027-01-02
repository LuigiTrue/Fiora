import { useEffect, useState } from 'react'
import { BrowserRouter, Routes, Route } from 'react-router-dom'
import { Tabs } from 'radix-ui'
import { Boxes, CircleCheck, CircleDashed, FileCheck2, Plus, Menu, PackageX, Warehouse } from 'lucide-react'
import { PageHeader, SectionPanel, StatCard } from '@/components/fiora/shared'
import { unitPrice } from '@/lib/format'
import { Quantity, Rate, Unit } from '@/components/shared/Quantity'
import { PageBanner } from '@/components/fiora/page-banner'
import { Breadcrumb, type Crumb } from '@/components/layout/Breadcrumb'
import { Sidebar, navigation, ModuleSearch } from '@/components/layout/Sidebar'
import { Button } from '@/components/ui/button'
import { Label } from '@/components/ui/label'
import { Input } from '@/components/ui/input'
import {
  Card,
  CardHeader,
  CardTitle,
  CardDescription,
  CardContent,
  CardFooter,
  CardAction,
} from '@/components/ui/card'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
  DialogFooter,
  DialogClose,
} from '@/components/ui/dialog'
import { Badge } from '@/components/ui/badge'
import { Skeleton } from '@/components/ui/skeleton'
import { Spinner } from '@/components/ui/spinner'
import { Switch } from '@/components/ui/switch'
import { PageTabList } from '@/components/ui/PageTabList'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Marker } from '@/components/ui/marker'
import { BarList } from '@/components/shared/BarList'
import { AccessLink } from '@/components/shared/AccessLink'
import { PasswordField } from '@/components/shared/PasswordField'
import { AccessNotice } from '@/features/access/AccessNotice'
import { ColumnChart } from '@/components/shared/ColumnChart'
import { StageList } from '@/features/opme/parts'
import '@/features/opme/opme.css'
import { PeriodFilter } from '@/components/shared/PeriodFilter'
import { CatalogChip } from '@/features/settings/CatalogParts'
import { ProductScopeBar } from '@/components/shared/ProductScope'
import type { Scope } from '@/lib/productScope'
import { rangeProblem } from '@/lib/period'
import { SegmentedChoice } from '@/components/shared/SegmentedChoice'
import { Table, Metric, ItemName } from '@/features/stock/presentation'
import { StockSelect } from '@/features/stock/StockSelect'
import { Select } from '@/features/tracking/shared'
import { StockStatus, statuses } from '@/features/product/status'

const items = navigation({ features: ['StockView', 'AnalysisView', 'ImportsView', 'PurchasingView', 'SolicitationsView', 'InvoicesView', 'InvoicesEdit', 'ReplenishmentView'] })
const variants = ['default', 'secondary', 'outline', 'destructive', 'ghost', 'link'] as const
const sizes = ['xs', 'sm', 'default', 'lg', 'icon-xs', 'icon-sm', 'icon', 'icon-lg'] as const
const options = ['Todos', 'Regular', 'Crítico']
const path: Crumb[] = [
  { href: '/Home', name: 'Visão geral' },
  { href: '/Estoque/Itens?situacao=Critico&sc=sem', name: 'Itens em estoque', filters: ['Críticos', 'Sem SC aberta'] },
  { href: '/Estoque/Produto/000123', name: 'Ampola de teste 10 mg/2 mL' },
  { href: '/PedidoCompras', name: 'Pedidos de compras' },
  { href: '/PedidoCompras?pedido=1', name: 'Pedido mensal de teste' },
  { href: '/Configuracoes', name: 'Configurações' },
]
// No Início, com filtros, com a tela anterior e com o menu das que não cabem.
const trails = [1, 2, 3, 6].map((stops) => path.slice(0, stops))
const tabs = [
  { id: 'inventory', label: 'Estoque' },
  { id: 'orders', label: 'Compras' },
]

function ReturnToApp() {
  // A entrada de desenvolvimento monta apenas o catálogo. Reabra o cliente normal ao sair dele.
  useEffect(() => window.location.reload(), [])
  return null
}

export default function Terracota() {
  return (
    <BrowserRouter>
      <Routes>
        <Route path="/design-system" element={<Library />} />
        <Route path="/dev/design-system" element={<Library />} />
        <Route path="*" element={<ReturnToApp />} />
      </Routes>
    </BrowserRouter>
  )
}

function Library() {
  const [mobile, open] = useState(false)
  const [collapsed, toggle] = useState(false)
  const [search, find] = useState(false)
  const [status, choose] = useState(options[0])
  return (
    <div className={collapsed ? 'app-shell sidebar-collapsed' : 'app-shell'}>
      <Sidebar
        items={items}
        current=""
        collapsed={collapsed}
        mobile={mobile}
        toggle={() => toggle(!collapsed)}
        close={() => open(false)}
        search={() => find(true)}
      />
      <ModuleSearch items={items} searchOpen={search} setSearchOpen={find} />
      <div className="app-workspace" inert={mobile}>
        <header className="app-topbar">
          <Breadcrumb crumbs={[{ href: '/Home', name: 'Visão geral' }, { href: '/design-system', name: 'Design System' }]}>
            <button className="mobile-menu icon-button" aria-label="Abrir menu" onClick={() => open(true)}>
              <Menu size={20} />
            </button>
          </Breadcrumb>
        </header>
        <main className="main-content">
          <PageHeader eyebrow="FIORA" title="Design System" description="Terracota · Componentes em uso" />
          <div className="grid min-w-0 grid-cols-1 gap-6">
            <SectionPanel title="Caminho de navegação">
              <div data-testid="breadcrumbs" className="grid min-w-0 gap-4 p-6 pt-0">
                {trails.map((crumbs) => (
                  <Breadcrumb key={crumbs.length} crumbs={crumbs} />
                ))}
              </div>
            </SectionPanel>
            <SectionPanel title="Botões">
              <div data-testid="buttons" className="grid gap-4 p-6 pt-0">
                <div className="flex flex-wrap gap-3">
                  {variants.map((v) => (
                    <Button variant={v} key={v}>
                      {v}
                    </Button>
                  ))}
                </div>
                <div className="flex flex-wrap items-center gap-3">
                  {sizes.map((s) => (
                    <Button key={s} size={s} aria-label={s}>
                      {s.startsWith('icon') ? <Plus /> : s}
                    </Button>
                  ))}
                </div>
                <div className="flex flex-wrap gap-3">
                  {variants.map((v) => (
                    <Button variant={v} key={v} disabled>
                      {v}
                    </Button>
                  ))}
                  <Button disabled aria-busy>
                    <Spinner />
                    Salvando
                  </Button>
                </div>
              </div>
            </SectionPanel>
            <SectionPanel title="Campos e seleção">
              <div className="filter-bar" data-testid="inputs">
                <Label>
                  Nome
                  <Input placeholder="Nome do produto" />
                </Label>
                <Label>
                  Inválido
                  <Input aria-invalid defaultValue="Código inválido" />
                </Label>
                <Label>
                  Somente leitura
                  <Input readOnly value="0001" />
                </Label>
                <Label>
                  Desabilitado
                  <Input disabled value="Indisponível" />
                </Label>
              </div>
              <div className="filter-bar" data-testid="selects">
                <Select label="Situação" value={status} onChange={choose} options={options} />
                <StockSelect
                  label="Filtrar"
                  value={status}
                  onChange={choose}
                  options={options.map((value) => ({ value, label: value }))}
                />
                <Label>
                  Ativo
                  <Switch defaultChecked />
                </Label>
                <Label>
                  Inativo
                  <Switch />
                </Label>
                <Label>
                  Bloqueado
                  <Switch disabled />
                </Label>
              </div>
            </SectionPanel>
            <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-4" data-testid="cards">
              <StatCard icon={Boxes} title="Itens" value="12" description="Produtos em estoque" />
              <StatCard icon={PackageX} title="Atalho com estado" value="3" unit="produtos" tone="critical" href="#barras" description="1 acaba em menos de 7 dias" />
              <Metric label="Consumo" value="123" detail="Último mês" icon={Boxes} />
              {(['default', 'sm'] as const).map((size) => (
                <Card key={size} size={size}>
                  <CardHeader>
                    <CardTitle>Estoque</CardTitle>
                    <CardDescription>{size}</CardDescription>
                    <CardAction>
                      <Boxes size={18} />
                    </CardAction>
                  </CardHeader>
                  <CardContent>12 itens</CardContent>
                  <CardFooter>Disponível</CardFooter>
                </Card>
              ))}
            </div>
            <SectionPanel title="Tabela e estados">
              <div className="flex flex-wrap gap-2 px-5" data-testid="badges">
                {(['default', 'secondary', 'outline', 'destructive'] as const).map((v) => (
                  <Badge key={v} variant={v}>
                    {v}
                  </Badge>
                ))}
              </div>
              <Table title="Itens" columns={['Produto', 'Disponível', 'Situação']}>
                <tr>
                  <td>
                    <ItemName name="Produto de teste" code="0001" />
                  </td>
                  <td>12</td>
                  <td>Regular</td>
                </tr>
                <tr>
                  <td>
                    <ItemName name="Produto de nota sem cadastro" code="NF-0002" unit="CX" link={false} />
                  </td>
                  <td>3</td>
                  <td>Sem link para a ficha</td>
                </tr>
              </Table>
            </SectionPanel>
            <SectionPanel title="Situação do estoque">
              <div className="flex flex-wrap gap-2 px-5 pb-4">{(Object.keys(statuses) as (keyof typeof statuses)[]).map(status => <StockStatus key={status} status={status} size="sm" />)}</div>
            </SectionPanel>
            <SectionPanel title="Números e unidades">
              <Table title="Números e unidades" columns={['Dado', 'Valor do banco', 'Na tela']} numeric={[2]}>
                <tr><th scope="row">Quantidade</th><td>1250.4 COMPRIMI DO</td><td className="numeric"><Quantity value={1250.4} unit="COMPRIMI DO" /></td></tr>
                <tr><th scope="row">Volume abaixo de 10</th><td>0.5 LITRO</td><td className="numeric"><Quantity value={0.5} unit="LITRO" /></td></tr>
                <tr><th scope="row">Média por dia</th><td>12.44 AMPOLA</td><td className="numeric"><Rate value={12.44} unit="AMPOLA" /></td></tr>
                <tr><th scope="row">Preço unitário</th><td>0.0375</td><td className="numeric">{unitPrice(0.0375)}</td></tr>
                <tr><th scope="row">Unidade sem sigla</th><td>CX C/ 50UN</td><td className="numeric"><Unit unit="CX C/ 50UN" /></td></tr>
              </Table>
            </SectionPanel>
            <CatalogBars />
            <CatalogColumns />
            <CatalogChoice />
            <CatalogChips />
            <CatalogScope />
            <CatalogPeriod />
            <CatalogStages />
            <CatalogAccess />
            <SectionPanel title="Navegação e feedback">
              <div className="grid min-w-0 gap-4 p-5 pt-0">
                <Tabs.Root defaultValue="inventory">
                  <PageTabList label="Módulo" tabs={tabs} />
                  {tabs.map((t) => (
                    <Tabs.Content value={t.id} key={t.id}>
                      {t.label}
                    </Tabs.Content>
                  ))}
                </Tabs.Root>
                <Dialog>
                  <DialogTrigger asChild>
                    <Button className="justify-self-start">Abrir diálogo</Button>
                  </DialogTrigger>
                  <DialogContent>
                    <DialogHeader>
                      <DialogTitle>Detalhes do item</DialogTitle>
                      <DialogDescription>Produto de teste</DialogDescription>
                    </DialogHeader>
                    <DialogFooter>
                      <DialogClose asChild>
                        <Button>Fechar diálogo</Button>
                      </DialogClose>
                    </DialogFooter>
                  </DialogContent>
                </Dialog>
                {(['default', 'separator', 'border'] as const).map((v) => (
                  <Marker key={v} variant={v}>
                    {v}
                  </Marker>
                ))}
                {(['default', 'destructive'] as const).map((v) => (
                  <Alert key={v} variant={v}>
                    <AlertTitle>{v}</AlertTitle>
                    <AlertDescription>Mensagem de exemplo</AlertDescription>
                  </Alert>
                ))}
                <Skeleton className="h-6" />
                <Spinner />
              </div>
            </SectionPanel>
            <PageBanner icon={Warehouse} context="Exemplo de contexto" title={<>Título com contraste<br />em duas linhas.</>}
              description="PageBanner: abertura de uma tela, com no máximo um botão." index="01 / EXEMPLO">
              <Button>Ação do banner</Button>
            </PageBanner>
          </div>
        </main>
      </div>
    </div>
  )
}

// Barras de uma série com filtro por linha, como no bloco de ruptura do Início.
function CatalogColumns() {
  const months = [120, 140, null, 135, 0, 150, 160, 155, 170, 165, 180, 60].map((value, i) => ({
    key: String(i), label: 'M' + (i + 1), title: 'Mês ' + (i + 1) + ' de teste', value, partial: i === 11,
  }))
  const days = Array.from({ length: 28 }, (_, i) => ({ key: String(i), label: 'D' + (i + 1), title: 'Dia ' + (i + 1), value: i % 9 === 4 ? null : (i * 7) % 11,
    note: i % 9 === 4 ? undefined : `${(i * 7) % 11} de 10 lotes` }))
  return <SectionPanel id="colunas" title="Colunas de uma série"
    description="ColumnChart: eixo do zero, média e tendência rotuladas, mês em andamento claro e faixa sem valor diferente de zero (com nome próprio, como Sem espelho). Detalhe opcional no tooltip e na tabela. Setas do teclado percorrem as colunas.">
    <div className="grid gap-6 px-5 pb-5" data-testid="columns">
      <ColumnChart label="Exemplo mensal" columns={months} format={v => v + ' un.'}
        references={[{ key: 'media', label: 'Média 143 un.', value: 143 }]}
        trend={{ from: 0, fromValue: 125, to: 10, toValue: 178, label: 'Tendência de alta' }} />
      <ColumnChart label="Exemplo diário" columns={days} format={v => v + ' un.'} every={7} height={150} gap="Sem espelho"
        references={[{ key: 'media', label: 'Média 5 un.', value: 5 }]} />
    </div>
  </SectionPanel>
}

// Escolha única entre poucas opções visíveis, como o tipo do produto em Configurações.
function CatalogChoice() {
  const [kind, setKind] = useState<string | null>('solution')
  const [loose, setLoose] = useState<string | null>(null)
  const options = [{ value: 'medication', label: 'Medicamento' }, { value: 'solution', label: 'Soro' }, { value: 'material', label: 'Material' }]
  return <SectionPanel id="escolha" title="Escolha segmentada"
    description="SegmentedChoice: botões de opção nativos com Tab para entrar e setas para trocar. Sem valor, nada fica marcado; abaixo de 640 px as opções dividem a largura.">
    <div className="flex flex-wrap items-end gap-6 px-5 pb-5" data-testid="choice">
      <SegmentedChoice legend="Tipo do produto" value={kind} options={options} onChange={setKind} />
      <SegmentedChoice legend="Compacta, sem valor" size="sm" value={loose} options={options} onChange={setLoose} />
      <SegmentedChoice legend="Desabilitada" size="sm" value="medication" options={options} onChange={() => undefined} disabled />
    </div>
  </SectionPanel>
}

// Tipo e espécies de um produto, como no catálogo de Configurações.
function CatalogChips() {
  return <SectionPanel id="etiquetas" title="Etiqueta de classificação"
    description="CatalogChip: tipo ou espécie do produto. Tracejada, com losango, é sugestão que ninguém confirmou.">
    <div className="flex flex-wrap gap-3 px-5 pb-5"><CatalogChip>Medicamento</CatalogChip><CatalogChip suggested>Antibiótico</CatalogChip></div>
  </SectionPanel>
}

// Filtro geral das telas com tabela de produtos: ligado, desligado na aba sem produtos e esperando a classificação.
const scopeClasses = { types: [{ id: 1, name: 'Medicamento' }, { id: 3, name: 'Material' }], groups: [{ id: 2, name: 'Classe' }],
  species: [{ id: 2, name: 'Antibiótico', groupId: 2 }, { id: 7, name: 'Refrigerado', groupId: null }], products: [{ code: '000123', typeId: null, species: [] }] }
function CatalogScope() {
  const [scope, setScope] = useState<Scope>({ type: '1', species: ['2', '7'] })
  return <SectionPanel id="tipo-especie" title="Filtro por tipo e espécie"
    description="ProductScope: fica acima das abas e vale para todas as tabelas de produtos da tela. Só oferece tipos e espécies em uso; o estado fica no endereço.">
    <div className="grid gap-5 px-5 pb-5" data-testid="product-scope">
      <ProductScopeBar classes={scopeClasses} scope={scope} change={setScope} note="Os indicadores do alto continuam com todos os produtos." />
      <ProductScopeBar classes={scopeClasses} scope={{ type: '3', species: [] }} change={() => undefined} idle />
      <ProductScopeBar classes={undefined} scope={{ type: '', species: [] }} change={() => undefined} />
    </div>
  </SectionPanel>
}

// Período com limite de 3 meses, usado nas telas de SC, e período aberto, usado no vencimento das notas.
function CatalogPeriod() {
  const [period, setPeriod] = useState({ from: '2026-01-15', to: '2026-03-31' })
  const [due, setDue] = useState({ from: '', to: '2026-01-10' })
  return <SectionPanel id="periodo" title="Filtro de período"
    description="PeriodFilter: duas datas nativas e limite de 3 meses. Período incompleto ou longo demais mostra o aviso e não muda a lista. Com check, a regra muda: no vencimento, uma data só já filtra.">
    <div className="grid justify-items-start gap-3 px-5 pb-5" data-testid="period"><PeriodFilter legend="Emissão" value={period} max="2026-12-31" onChange={setPeriod} />
      <PeriodFilter legend="Vencimento" value={due} check={rangeProblem} onChange={setDue} /></div>
  </SectionPanel>
}

// Andamento de uma nota, no topo do processo de OPME e da nota aberta na Captura.
function CatalogStages() {
  return <SectionPanel id="andamento" title="Andamento dos documentos"
    description="StageList: em que ponto está cada documento da nota. Concluído em verde, em andamento em terracota e pendente sem cor, sempre com texto.">
    <div data-testid="stages"><StageList label="Exemplo de andamento" stages={[
      { id: 'nota', label: 'Nota fiscal', text: 'Enviada para assinatura', tone: 'done', Icon: CircleCheck },
      { id: 'cotacao', label: 'Cotação', text: 'Salva, sem envio', tone: 'part', Icon: FileCheck2 },
      { id: 'entrada', label: 'Entrada', text: 'Pendente', tone: 'none', Icon: CircleDashed },
      { id: 'cartao', label: 'Cartão no Trello', text: 'Pendente', tone: 'none', Icon: CircleDashed },
    ]} /></div>
  </SectionPanel>
}

// Peças do controle de acesso: aviso, link que respeita a permissão e campo de senha.
function CatalogAccess() {
  return <SectionPanel id="acesso" title="Acesso"
    description="AccessNotice: o que falta e quem resolve. AccessLink: vira texto quando o destino não está liberado. PasswordField: senha com o botão de mostrar.">
    <div className="grid gap-4 px-5 pb-5" data-testid="access">
      <AccessNotice title="Nenhum produto liberado para você">Falta liberar pelo menos um estoque e um tipo de produto. Procure quem administra o Fiora.</AccessNotice>
      <p><AccessLink to="/Estoque/Itens">Itens em estoque</AccessLink></p>
      <div className="max-w-sm"><PasswordField label="Senha nova" autoComplete="off" /></div>
    </div>
  </SectionPanel>
}

function CatalogBars() {
  const [selected, setSelected] = useState<string | null>(null)
  const bars = [['1', 4], ['2', 9], ['3', 0], ['4', 2]].map(([key, value]) => ({
    key: String(key), label: 'Mês ' + key, detail: 'período de teste', value: Number(value), display: String(value),
    description: `Mês ${key}: ${value} produtos`,
  }))
  return <SectionPanel id="barras" title="Barras de uma série" description="BarList: base comum, valor na ponta; com onSelect cada linha filtra o detalhe.">
    <div className="grid gap-4 px-5 pb-5" data-testid="bars">
      <BarList label="Exemplo com filtro" bars={bars} selected={selected} onSelect={setSelected} />
      <BarList label="Exemplo só leitura" bars={bars.slice(0, 2)} />
    </div>
  </SectionPanel>
}
