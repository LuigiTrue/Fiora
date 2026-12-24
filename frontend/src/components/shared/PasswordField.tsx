import { useId, useState, type ComponentProps } from 'react'
import { Eye, EyeOff } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { cn } from '@/lib/utils'

/** Campo de senha com o botão que mostra o que foi digitado. `large` é a medida da entrada. */
export function PasswordField({ label, large, className, ...props }: { label: string; large?: boolean } & Omit<ComponentProps<typeof Input>, 'type' | 'size'>) {
  const own = useId()
  const id = props.id ?? own
  const [visible, setVisible] = useState(false)
  const action = visible ? 'Ocultar senha' : 'Mostrar senha'
  return <div className="grid gap-[.45rem]">
    <label htmlFor={id}>{label}</label>
    <div className="relative">
      <Input {...props} id={id} type={visible ? 'text' : 'password'} autoCapitalize="none" autoCorrect="off" spellCheck={false}
        className={cn('[&::-ms-reveal]:hidden', large ? 'h-12 pe-14 text-base' : 'h-[42px] pe-12', className)} />
      <Button type="button" variant="ghost" size="icon" aria-controls={id} aria-label={action} title={action}
        className={cn('absolute p-0 text-muted-foreground focus-visible:-outline-offset-2', large ? 'inset-e-0.5 top-0.5 size-11' : 'inset-e-px top-px size-10')}
        onClick={() => setVisible(shown => !shown)}>
        {visible ? <EyeOff aria-hidden="true" /> : <Eye aria-hidden="true" />}
      </Button>
    </div>
  </div>
}
