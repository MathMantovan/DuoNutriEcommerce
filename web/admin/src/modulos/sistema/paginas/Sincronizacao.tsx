import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { Aviso, Botao, Card, Carregando, ErroQuery, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR } from '@/compartilhado/lib/format'
import type { Config } from '@/compartilhado/lib/tipos'

const RECURSOS = [
  { id: 'canais', rotulo: 'Canais de venda', nota: 'Diário, às 3h' },
  { id: 'produtos', rotulo: 'Produtos', nota: 'A cada hora' },
  { id: 'pedidos', rotulo: 'Pedidos', nota: 'A cada 10 min' },
  { id: 'estoque', rotulo: 'Saldos de estoque', nota: 'A cada 15 min' },
]

export default function Sincronizacao() {
  const qc = useQueryClient()
  const config = useQuery({ queryKey: ['config'], queryFn: () => api.get<Config>('/config'), refetchInterval: 10_000 })
  const sincronizar = useMutation({
    mutationFn: (recurso: string) => api.post(`/admin/sistema/sync/${recurso}`),
    // O job roda em segundo plano: o estado novo chega no refetch seguinte.
    onSuccess: () => setTimeout(() => qc.invalidateQueries({ queryKey: ['config'] }), 3000),
  })

  const c = config.data
  const conectado = !!c?.bling.conectado
  const estado = (r: string) => c?.sincronizacoes.find((s) => s.recurso === r)

  return (
    <>
      <Titulo
        sub="Cada recurso é puxado do Bling no seu próprio intervalo. Sincronizar na mão só enfileira o job: nada é gravado direto daqui."
        acao={
          <Botao disabled={!conectado || sincronizar.isPending} onClick={() => sincronizar.mutate('tudo')}>
            Sincronizar tudo agora
          </Botao>
        }
      >
        Sincronização
      </Titulo>

      {config.isPending && <Carregando />}
      {config.isError && <ErroQuery erro={config.error} />}

      {c && !conectado && (
        <div className="mb-5">
          <Aviso tipo="alerta">
            O Bling não está conectado, então nada está sendo sincronizado. Conecte em{' '}
            <Link to="/sistema/bling" className="font-semibold underline">
              Sistema › Bling
            </Link>
            .
          </Aviso>
        </div>
      )}

      {c && (
        <Card titulo="Recursos">
          <ul className="divide-y divide-borda/70">
            {RECURSOS.map((r) => {
              const s = estado(r.id)
              return (
                <li key={r.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
                  <div className="min-w-0">
                    <p className="text-sm font-medium">{r.rotulo}</p>
                    <p className="mt-0.5 text-xs text-suave">
                      {s?.ultimaExecucaoOk ? `Última: ${dataHoraBR(s.ultimaExecucaoOk)} · ${s.ultimoResumo}` : 'Nunca sincronizado'} · {r.nota}
                    </p>
                  </div>
                  <Botao variante="neutro" disabled={!conectado || sincronizar.isPending} onClick={() => sincronizar.mutate(r.id)}>
                    Sincronizar
                  </Botao>
                </li>
              )
            })}
          </ul>

          {sincronizar.isSuccess && <p className="mt-3 text-sm text-marca-700">Enfileirado. O resultado aparece acima em instantes.</p>}
          {sincronizar.isError && (
            <div className="mt-3">
              <Aviso tipo="erro">{(sincronizar.error as Error).message}</Aviso>
            </div>
          )}

          <p className="mt-4 max-w-[70ch] text-xs text-suave">
            Sincronizar tudo respeita a ordem canais → produtos → pedidos → estoque, porque pedido e saldo dependem dos dois primeiros. Fila de jobs:{' '}
            <a className="underline" href="http://localhost:8080/hangfire" target="_blank" rel="noreferrer">
              /hangfire
            </a>{' '}
            (somente neste computador).
          </p>
        </Card>
      )}
    </>
  )
}
