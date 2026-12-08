import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { NavLink, Outlet, useLocation } from 'react-router-dom'
import { Aviso, cx } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import type { Config } from '@/compartilhado/lib/tipos'
import { INICIO, MODULOS, grupoAtivo, moduloDoCaminho, type GrupoNav, type ModulosAtivos } from './nav'

type Alerta = { codigo: string; severidade: 'Info' | 'Alerta' | 'Erro'; mensagem: string; quantidade: number }

const foco = 'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-marca-600'

function IconeMenu() {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="1.75" strokeLinecap="round">
      <path d="M4 7h16M4 12h16M4 17h16" />
    </svg>
  )
}

function Item({ item, onNavegar }: { item: { to: string; rotulo: string }; onNavegar: () => void }) {
  return (
    <NavLink
      to={item.to}
      end={item.to === '/'}
      onClick={onNavegar}
      className={({ isActive }) =>
        cx(
          'block rounded-lg px-3 py-1.5 text-sm font-medium transition',
          foco,
          isActive ? 'bg-marca-50 text-marca-700' : 'text-slate-600 hover:bg-slate-50 hover:text-tinta',
        )
      }
    >
      {item.rotulo}
    </NavLink>
  )
}

function Grupo({ grupo, onNavegar }: { grupo: GrupoNav; onNavegar: () => void }) {
  return (
    <div>
      <p className="px-3 pt-4 pb-1 text-[11px] font-semibold uppercase tracking-wide text-slate-600">{grupo.rotulo}</p>
      <div className="space-y-0.5">
        {grupo.itens.map((i) => (
          <Item key={i.to} item={i} onNavegar={onNavegar} />
        ))}
      </div>
    </div>
  )
}

function IconeSeta({ aberto }: { aberto: boolean }) {
  return (
    <svg
      viewBox="0 0 24 24"
      aria-hidden="true"
      className={cx('h-4 w-4 shrink-0 transition-transform duration-200 ease-out motion-reduce:transition-none', aberto && 'rotate-90')}
      fill="none"
      stroke="currentColor"
      strokeWidth="1.75"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d="M9 6l6 6-6 6" />
    </svg>
  )
}

/** Modulo em sanfona: o cabecalho abre e fecha a lista. Fechado, a lista sai da ordem de tabulacao (inert). */
function Sanfona({
  grupo, aberto, ativo, onAlternar, onNavegar,
}: { grupo: GrupoNav; aberto: boolean; ativo: boolean; onAlternar: () => void; onNavegar: () => void }) {
  const idLista = `nav-${grupo.id}`
  return (
    <div>
      <button
        type="button"
        aria-expanded={aberto}
        aria-controls={idLista}
        onClick={onAlternar}
        className={cx(
          'flex w-full items-center justify-between rounded-lg px-3 py-2 text-sm font-medium transition',
          foco,
          // Fechado e com a pagina atual dentro: o cabecalho mantem a marca de "voce esta aqui".
          ativo ? 'text-marca-700' : 'text-slate-700 hover:bg-slate-50 hover:text-tinta',
          ativo && !aberto && 'bg-marca-50',
        )}
      >
        {grupo.rotulo}
        <IconeSeta aberto={aberto} />
      </button>
      <div
        id={idLista}
        className={cx(
          'grid transition-[grid-template-rows] duration-200 ease-out motion-reduce:transition-none',
          aberto ? 'grid-rows-[1fr]' : 'grid-rows-[0fr]',
        )}
      >
        <div className="overflow-hidden" inert={!aberto}>
          <div className="space-y-0.5 pb-1 pl-3 pt-0.5">
            {grupo.itens.map((i) => (
              <Item key={i.to} item={i} onNavegar={onNavegar} />
            ))}
          </div>
        </div>
      </div>
    </div>
  )
}

export function Layout({ usuario, modulos }: { usuario: string; modulos: ModulosAtivos }) {
  const qc = useQueryClient()
  const [aberto, setAberto] = useState(false)
  const { pathname } = useLocation()
  const config = useQuery({ queryKey: ['config'], queryFn: () => api.get<Config>('/config') })
  const alertas = useQuery({ queryKey: ['alertas'], queryFn: () => api.get<Alerta[]>('/alertas'), refetchInterval: 60_000 })

  const sair = async () => {
    await api.post('/auth/logout')
    qc.clear()
    qc.setQueryData(['me'], null)
  }

  const fechar = () => setAberto(false)
  const grupos = MODULOS.filter((g) => !g.rodape && grupoAtivo(g, modulos))
  const rodape = MODULOS.filter((g) => g.rodape)

  // Sanfona: todos fechados por padrao (a visao geral e a porta de entrada). O modulo da pagina atual abre
  // sozinho, e entrar noutro modulo abre o dele sem fechar o que a pessoa abriu na mao.
  const moduloAtual = moduloDoCaminho(pathname)
  const [abertos, setAbertos] = useState<Set<string>>(() => new Set(moduloAtual ? [moduloAtual] : []))
  const [ultimoModulo, setUltimoModulo] = useState(moduloAtual)
  if (moduloAtual !== ultimoModulo) {
    setUltimoModulo(moduloAtual)
    if (moduloAtual) setAbertos((a) => new Set(a).add(moduloAtual))
  }
  const alternar = (id: string) =>
    setAbertos((a) => {
      const n = new Set(a)
      if (!n.delete(id)) n.add(id)
      return n
    })
  // O banner de Bling desconectado nao se repete na propria pagina que resolve o problema.
  const naSistema = pathname.startsWith('/sistema')

  return (
    <div className="flex min-h-full">
      <aside
        className={cx(
          // Em telas grandes a barra gruda na viewport: sem isso ela estica ate a altura do documento
          // e o grupo Sistema e o botao Sair so aparecem no fim da rolagem da pagina.
          'fixed inset-y-0 left-0 z-40 w-60 shrink-0 border-r border-borda bg-white transition-transform md:sticky md:top-0 md:h-screen md:translate-x-0',
          aberto ? 'translate-x-0' : '-translate-x-full',
        )}
      >
        <div className="flex h-full flex-col">
          <div className="px-5 py-5">
            <p className="text-lg font-semibold tracking-tight text-marca-700">DuoNutri</p>
            <p className="text-xs text-slate-600">Painel de administração</p>
          </div>

          <nav className="flex-1 overflow-y-auto px-3 pb-2" aria-label="Principal">
            <Item item={INICIO} onNavegar={fechar} />
            <div className="mt-2 space-y-0.5">
              {grupos.map((g) => (
                <Sanfona
                  key={g.id}
                  grupo={g}
                  aberto={abertos.has(g.id)}
                  ativo={moduloAtual === g.id}
                  onAlternar={() => alternar(g.id)}
                  onNavegar={fechar}
                />
              ))}
            </div>
          </nav>

          <div className="border-t border-borda px-3 pb-2">
            {rodape.map((g) => (
              <Grupo key={g.id} grupo={g} onNavegar={fechar} />
            ))}
          </div>

          <div className="border-t border-borda p-4 text-sm">
            <p className="truncate text-slate-600">{usuario}</p>
            <button type="button" onClick={sair} className={cx('mt-1 rounded font-medium text-tinta hover:underline', foco)}>
              Sair
            </button>
          </div>
        </div>
      </aside>

      {aberto && <button type="button" aria-label="Fechar menu" className="fixed inset-0 z-30 bg-slate-900/30 md:hidden" onClick={fechar} />}

      <div className="min-w-0 flex-1">
        <header className="flex items-center gap-3 border-b border-borda bg-white px-4 py-3 md:hidden">
          <button
            type="button"
            onClick={() => setAberto(true)}
            aria-label="Abrir menu"
            aria-expanded={aberto}
            className={cx('rounded-lg border border-borda p-1.5 text-slate-600 transition hover:bg-slate-50 hover:text-tinta', foco)}
          >
            <IconeMenu />
          </button>
          <span className="font-semibold text-marca-700">DuoNutri</span>
        </header>

        <main className="mx-auto max-w-7xl p-4 md:p-8">
          {config.data && !config.data.bling.conectado && !naSistema && (
            <div className="mb-5">
              <Aviso tipo="alerta">
                O Bling não está conectado, então pedidos e estoque não estão sendo sincronizados. Conecte em{' '}
                <NavLink to="/sistema/bling" className="font-semibold underline">
                  Sistema › Bling
                </NavLink>
                .
              </Aviso>
            </div>
          )}
          {alertas.data?.map((a) => (
            <div key={a.codigo} className="mb-3">
              <Aviso tipo={a.severidade === 'Erro' ? 'erro' : 'alerta'}>
                {a.mensagem} <strong className="num">({a.quantidade})</strong>
              </Aviso>
            </div>
          ))}
          <Outlet />
        </main>
      </div>
    </div>
  )
}
