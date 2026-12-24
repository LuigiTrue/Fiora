import { useRef, useState, type ChangeEvent, type FormEvent } from 'react'
import { Upload, UserRound } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { useNotifications } from '@/components/layout/Notifications'
import type { Session } from '@/api/client'
import { PasswordForm } from '@/features/access/PasswordForm'
import '@/features/access/access.css'
import './settings.css'
import { preferenceKey, savePreference, useProfile } from './preferences'

async function thumbnail(file: File) {
  if (!['image/jpeg','image/png','image/webp'].includes(file.type) || file.size > 5*1024*1024) {
    throw new Error('Selecione uma imagem JPG, PNG ou WebP de até 5 MB.')
  }
  const bitmap = await createImageBitmap(file)
  try {
    const canvas=document.createElement('canvas')
    canvas.width=canvas.height=192
    const ctx=canvas.getContext('2d')
    if (!ctx) throw new Error()
    const side=Math.min(bitmap.width,bitmap.height)
    ctx.fillStyle=getComputedStyle(document.body).backgroundColor
    ctx.fillRect(0,0,192,192)
    ctx.drawImage(bitmap,(bitmap.width-side)/2,(bitmap.height-side)/2,side,side,0,0,192,192)
    return canvas.toDataURL('image/jpeg',.85)
  } finally {bitmap.close()}
}
export function AccountSettings({user}:{user:Session}) {
  const saved=useProfile(user.username,user.name)
  const [profile,setProfile]=useState(saved)
  const [error,setError]=useState('')
  const [reading,setReading]=useState(false)
  const {notify}=useNotifications()
  const input=useRef<HTMLInputElement>(null)
  async function photo(e:ChangeEvent<HTMLInputElement>) {
    const file=e.target.files?.[0];e.target.value=''
    if(!file)return
    setReading(true);setError('')
    try {
      const image=await thumbnail(file)
      setProfile(prev=>({...prev,photo:image}))
    } catch (err) {setError(err instanceof Error && err.message.startsWith('Selecione') ? err.message : 'Não foi possível ler a imagem. Escolha outra foto.')}
    finally {setReading(false)}
  }
  function save(e:FormEvent) {
    e.preventDefault()
    const name=profile.name.trim()
    if (!name) {setError('Informe o nome que deve aparecer no perfil.');return}
    const next={...profile,name,job:profile.job.trim()}
    try {savePreference(preferenceKey(user.username,'profile'),next);setProfile(next);setError('');notify('Preferências salvas neste navegador.')}
    catch {setError('Não foi possível salvar o perfil neste navegador.')}
  }
  return <div className="cfg-page"><section className="stk-panel"><h2>Conta autenticada</h2>
    <dl className="stk-facts"><div><dt>Nome</dt><dd>{user.name}</dd></div><div><dt>Usuário</dt><dd>{user.username}</dd></div>
      <div><dt>Acesso</dt><dd>{user.admin ? 'Administrador' : user.complete ? 'Todos os estoques e tipos de produto' : user.features.length ? 'Parte dos estoques e tipos de produto' : 'Sem acesso liberado'}</dd></div></dl></section>
    <div className="cfg-account"><form className="cfg-panel cfg-form" onSubmit={save}><h2>Preferências deste navegador</h2>
    <div className="cfg-photo-row"><div className="cfg-photo">{profile.photo?<img src={profile.photo} alt="Foto de perfil"/>:<UserRound size={30} aria-hidden="true"/>}</div>
      <div><Button type="button" variant="outline" disabled={reading} onClick={()=>input.current?.click()}><Upload size={16}/>{reading?'Lendo imagem…':'Escolher foto'}</Button>
      <input hidden ref={input} type="file" aria-label="Arquivo da foto" accept="image/jpeg,image/png,image/webp" onChange={photo}/>
      {profile.photo && <button type="button" disabled={reading} className="cfg-text-button" onClick={()=>setProfile({...profile,photo:''})}>Remover</button>}
      <small>JPG, PNG ou WebP · Até 5 MB</small></div></div>
    <div className="cfg-pair"><label className="cfg-field">Nome de exibição<Input required maxLength={100} value={profile.name} onChange={e=>setProfile({...profile,name:e.target.value})}/></label>
    <label className="cfg-field">Função profissional<Input maxLength={100} placeholder="Ex.: Farmacêutica" value={profile.job} onChange={e=>setProfile({...profile,job:e.target.value})}/></label></div>
    {error && <p role="alert">{error}</p>}<footer className="cfg-actions"><Button type="submit" disabled={reading}>Salvar preferências</Button></footer>
    </form>
    <section className="cfg-panel cfg-form" aria-labelledby="cfg-password"><h2 id="cfg-password">Senha</h2>
      <p className="cfg-meta">Ao trocar, seu usuário sai dos outros computadores e celulares.</p>
      <PasswordForm username={user.username} done={() => notify('Senha trocada.')} /></section></div></div>
}
