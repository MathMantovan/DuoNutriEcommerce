import { useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Aviso, Botao, Campo, Entrada } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'

export default function Login() {
  const qc = useQueryClient()
  const [usuario, setUsuario] = useState('admin')
  const [senha, setSenha] = useState('')
  const [erro, setErro] = useState<string | null>(null)
  const [enviando, setEnviando] = useState(false)

  const entrar = async (e: FormEvent) => {
    e.preventDefault()
    setEnviando(true)
    setErro(null)
    try {
      await api.post('/auth/login', { usuario, senha })
      await qc.invalidateQueries({ queryKey: ['me'] })
    } catch (err) {
      setErro(err instanceof Error ? err.message : 'Falha no login.')
    } finally {
      setEnviando(false)
    }
  }

  return (
    <div className="flex min-h-full items-center justify-center p-4">
      <form onSubmit={entrar} className="w-full max-w-sm space-y-4 rounded-xl border border-borda bg-white p-6">
        <div>
          <h1 className="text-xl font-semibold tracking-tight text-marca-700">DuoNutri</h1>
          <p className="text-sm text-suave">Entre para ver o painel.</p>
        </div>
        {erro && <Aviso tipo="erro">{erro}</Aviso>}
        <Campo rotulo="Usuário">
          <Entrada value={usuario} onChange={(e) => setUsuario(e.target.value)} autoComplete="username" required />
        </Campo>
        <Campo rotulo="Senha">
          <Entrada type="password" value={senha} onChange={(e) => setSenha(e.target.value)} autoComplete="current-password" required autoFocus />
        </Campo>
        <Botao type="submit" disabled={enviando} className="w-full">{enviando ? 'Entrando…' : 'Entrar'}</Botao>
      </form>
    </div>
  )
}
