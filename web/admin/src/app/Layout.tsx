import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { api } from '../lib/api'
import type { Config } from '../lib/tipos'
import { Aviso, cx } from './ui'

const MENU = [
  { to: '/', rotulo: 'Visão geral', fim: true },
  { to: '/catalogo', rotulo: 'Catálogo' },
  { to: '/estoque', rotulo: 'Estoque' },
  { to: '/movimentacoes', rotulo: 'Movimentações' },
  { to: '/vendas-diretas', rotulo: 'Vendas diretas' },
  { to: '/pedidos', rotulo: 'Pedidos' },
  { to: '/pedidos-loja', rotulo: 'Pedidos da loja' },
  { to: '/financeiro', rotulo: 'Financeiro' },
  { to: '/dre', rotulo: 'DRE' },
  { to: '/margem', rotulo: 'Margem' },
  { to: '/importacoes', rotulo: 'Importações' },
  { to: '/configuracoes', rotulo: 'Configurações' },
]

export function Layout({ usuario }: { usuario: string }) {
  const qc = useQueryClient()
  const [aberto, setAberto] = useState(false)
  const config = useQuery({ queryKey: ['config'], queryFn: () => api.get<Config>('/config') })
  const alertas = useQuery({ queryKey: ['alertas'], queryFn: () => api.get<{ codigo: string; severidade: 'Info' | 'Alerta' | 'Erro'; mensagem: string; quantidade: number }[]>('/alertas'), refetchInterval: 60_000 })

  const sair = async () => {
    await api.post('/auth/logout')
    qc.clear()
    qc.setQueryData(['me'], null)
  }

  return (
    <div className="flex min-h-full">
      <aside className={cx('fixed inset-y-0 left-0 z-40 w-60 shrink-0 border-r border-borda bg-white transition-transform md:static md:translate-x-0', aberto ? 'translate-x-0' : '-translate-x-full')}>
        <div className="flex h-full flex-col">
          <div className="px-5 py-5">
            <p className="text-lg font-semibold tracking-tight text-marca-700">DuoNutri</p>
            <p className="text-xs text-suave">Vendas, estoque e financeiro</p>
          </div>
          <nav className="flex-1 space-y-0.5 px-3" aria-label="Principal">
            {MENU.map((m) => (
              <NavLink
                key={m.to}
                to={m.to}
                end={m.fim}
                onClick={() => setAberto(false)}
                className={({ isActive }) =>
                  cx('block rounded-lg px-3 py-2 text-sm font-medium transition', isActive ? 'bg-marca-50 text-marca-700' : 'text-suave hover:bg-slate-50 hover:text-tinta')
                }
              >
                {m.rotulo}
              </NavLink>
            ))}
          </nav>
          <div className="border-t border-borda p-4 text-sm">
            <p className="truncate text-suave">{usuario}</p>
            <button type="button" onClick={sair} className="mt-1 font-medium text-tinta hover:underline">Sair</button>
          </div>
        </div>
      </aside>
      {aberto && <button type="button" aria-label="Fechar menu" className="fixed inset-0 z-30 bg-slate-900/30 md:hidden" onClick={() => setAberto(false)} />}

      <div className="min-w-0 flex-1">
        <header className="flex items-center gap-3 border-b border-borda bg-white px-4 py-3 md:hidden">
          <button type="button" onClick={() => setAberto(true)} aria-label="Abrir menu" className="rounded-lg border border-borda px-2.5 py-1.5">☰</button>
          <span className="font-semibold text-marca-700">DuoNutri</span>
        </header>
        <main className="mx-auto max-w-7xl p-4 md:p-8">
          {config.data && !config.data.bling.conectado && (
            <div className="mb-5">
              <Aviso tipo="alerta">
                O Bling ainda não está conectado, então pedidos e estoque não estão sendo sincronizados. Conecte em{' '}
                <NavLink to="/configuracoes" className="font-semibold underline">Configurações</NavLink>.
              </Aviso>
            </div>
          )}
          {alertas.data?.map((a) => (
            <div key={a.codigo} className="mb-3"><Aviso tipo={a.severidade === 'Erro' ? 'erro' : 'alerta'}>{a.mensagem} <strong>({a.quantidade})</strong></Aviso></div>
          ))}
          <Outlet />
        </main>
      </div>
    </div>
  )
}
