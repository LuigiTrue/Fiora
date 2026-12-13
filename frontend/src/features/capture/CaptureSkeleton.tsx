import { Card, CardContent } from '@/components/ui/card'
import { Skeleton } from '@/components/ui/skeleton'

export function CaptureSkeleton({ result = false }: { result?: boolean }) {
  return <Card className="mx-auto w-full max-w-4xl" role="status" aria-label={result ? 'Consultando a nota' : 'Carregando captura'}>
    <CardContent className="grid gap-4">
      <Skeleton className="h-5 w-44" />
      <Skeleton className="h-11 w-full" />
      <div className="flex gap-4"><Skeleton className="h-10 grow" /><Skeleton className="h-10 w-24" /></div>
      {!result && <Skeleton className="ml-auto h-10 w-48" />}
    </CardContent>
  </Card>
}
