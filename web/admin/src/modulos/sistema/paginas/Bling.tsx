import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { Aviso, Badge, Card, Carregando, ErroQuery, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR } from '@/compartilhado/lib/format'
import type { Config } from '@/compartilhado/lib/tipos'

export default function Bling() {
  // O callback do OAuth volta para esta pagina com ?bling=ok|erro|erro-state (ver AuthEndpoints.MapBling).
  const [params] = useSearchParams()
  const resultado = params.get('bling')
  const config = useQuery({ queryKey: ['config'], queryFn: () => api.get<Config>('/config'), refetchInterval: 10_000 })
  const c = config.data

  return (
    <>
      <Titulo sub="O Bling é a fonte da verdade de SKU, saldo de estoque, pedidos de todos os canais e NF-e. Sem esta conexão, o painel trabalha com dados velhos.">
        Bling
      </Titulo>

      {resultado === 'ok' && (
        <div className="mb-4">
          <Aviso tipo="ok">Bling conectado com sucesso.</Aviso>
        </div>
      )}
      {resultado?.startsWith('erro') && (
        <div className="mb-4">
          <Aviso tipo="erro">
            Não foi possível conectar ao Bling ({resultado}). Confira o client id, o client secret e o link de redirecionamento cadastrado no app do Bling, e
            tente de novo.
          </Aviso>
        </div>
      )}

      <div className="grid gap-5 lg:grid-cols-2">
        <Card titulo="Conexão">
          {config.isPending && <Carregando />}
          {config.isError && <ErroQuery erro={config.error} />}
          {c && (
            <div className="space-y-4">
              <div className="flex flex-wrap items-center gap-2">
                {c.bling.conectado ? <Badge cor="verde">Conectado</Badge> : <Badge cor="vermelho">Não conectado</Badge>}
                {c.bling.readOnly ? (
                  <Badge cor="amarelo" title="BLING_READ_ONLY=true">
                    Somente leitura
                  </Badge>
                ) : (
                  <Badge cor="azul">Escrita liberada</Badge>
                )}
              </div>
              {c.bling.conectado && <p className="text-sm text-suave">Token válido até {dataHoraBR(c.bling.expiraEm)}, renovado automaticamente.</p>}
              <a
                href="/api/auth/bling/login"
                className="inline-flex items-center rounded-lg bg-marca-600 px-3.5 py-2 text-sm font-medium text-white transition hover:bg-marca-700 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-marca-600"
              >
                {c.bling.conectado ? 'Reconectar ao Bling' : 'Conectar ao Bling'}
              </a>
            </div>
          )}
        </Card>

        <Card titulo="Modo de escrita">
          <div className="space-y-3 text-sm">
            <p className="max-w-[70ch] text-suave">
              O Bling não tem ambiente de testes, por isso a escrita é liberada por SKU. Em modo somente leitura as movimentações ficam salvas aqui, mas não
              são enviadas.
            </p>
            {c?.bling.readOnly ? (
              <Aviso tipo="alerta">
                Para liberar, defina <code className="rounded bg-amber-100/70 px-1 py-0.5 font-mono text-xs">BLING_READ_ONLY=false</code> no .env e reinicie
                a API. Para liberar só alguns produtos, use{' '}
                <code className="rounded bg-amber-100/70 px-1 py-0.5 font-mono text-xs">BLING_SKUS_PILOTO</code>.
              </Aviso>
            ) : (
              <Aviso tipo="info">
                A escrita está liberada: movimentações de estoque e pedidos da loja são enviados ao Bling. O saldo continua sendo calculado lá, nunca aqui.
              </Aviso>
            )}
          </div>
        </Card>
      </div>
    </>
  )
}
