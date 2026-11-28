import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { useSearchParams } from 'react-router-dom'
import { Aviso, Badge, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Titulo } from '../components/ui'
import { api } from '../lib/api'
import { dataHoraBR, hojeISO, moeda } from '../lib/format'
import type { Canal, Config, Embalagem } from '../lib/tipos'

const NOMES: Record<string, string> = { canais: 'Canais de venda', produtos: 'Produtos', pedidos: 'Pedidos', estoque: 'Saldos de estoque' }
const ORDEM = ['canais', 'produtos', 'pedidos', 'estoque']

function Taxas({ canal }: { canal: Canal }) {
  const qc = useQueryClient()
  const [v, setV] = useState({ comissaoPct: String(canal.taxas?.comissaoPct ?? 0), taxaFixa: String(canal.taxas?.taxaFixa ?? 0), impostoPct: String(canal.taxas?.impostoPct ?? 0), porItem: canal.taxas?.taxaFixaPorItem ?? false })
  const salvar = useMutation({
    mutationFn: () => api.put(`/canais/${canal.id}/taxas`, { comissaoPct: Number(v.comissaoPct), taxaFixa: Number(v.taxaFixa), impostoPct: Number(v.impostoPct), taxaFixaPorItem: v.porItem }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['canais'] }),
  })
  return (
    <div className="grid items-end gap-3 border-b border-borda/70 py-3 last:border-0 sm:grid-cols-[1fr_repeat(2,7rem)_auto_7rem_auto]">
      <span className="text-sm font-medium">{canal.nome}</span>
      <Campo rotulo="Comissão (%)"><Entrada type="number" min={0} max={100} step="0.01" value={v.comissaoPct} onChange={(e) => setV({ ...v, comissaoPct: e.target.value })} /></Campo>
      <Campo rotulo="Taxa fixa (R$)"><Entrada type="number" min={0} step="0.01" value={v.taxaFixa} onChange={(e) => setV({ ...v, taxaFixa: e.target.value })} /></Campo>
      <label className="flex items-center gap-1 pb-2 text-xs text-suave"><input type="checkbox" checked={v.porItem} onChange={(e) => setV({ ...v, porItem: e.target.checked })} />fixa por item</label>
      <Campo rotulo="Imposto (%)"><Entrada type="number" min={0} max={100} step="0.01" value={v.impostoPct} onChange={(e) => setV({ ...v, impostoPct: e.target.value })} /></Campo>
      <Botao variante="neutro" disabled={salvar.isPending} onClick={() => salvar.mutate()}>{salvar.isSuccess ? 'Salvo ✓' : 'Salvar'}</Botao>
    </div>
  )
}

export default function Configuracoes() {
  const qc = useQueryClient()
  const [params] = useSearchParams()
  const resultado = params.get('bling')
  const config = useQuery({ queryKey: ['config'], queryFn: () => api.get<Config>('/config'), refetchInterval: 10_000 })
  const canais = useQuery({ queryKey: ['canais'], queryFn: () => api.get<Canal[]>('/canais') })
  const hoje = hojeISO()
  const embalagens = useQuery({ queryKey: ['embalagem'], queryFn: () => api.get<Embalagem[]>('/embalagem', { de: hoje.slice(0, 8) + '01', ate: hoje }) })

  const recalcular = useMutation({ mutationFn: () => api.post<{ atualizados: number }>('/financeiro/recalcular-estimados'), onSuccess: () => qc.invalidateQueries() })
  const sincronizar = useMutation({ mutationFn: (r: string) => api.post(`/sync/${r}`), onSuccess: () => setTimeout(() => qc.invalidateQueries({ queryKey: ['config'] }), 3000) })

  const [emb, setEmb] = useState({ data: hoje, valor: '', canalId: '', observacao: '' })
  const addEmb = useMutation({
    mutationFn: () => api.post('/embalagem', { data: emb.data, valor: Number(emb.valor), canalId: emb.canalId ? Number(emb.canalId) : null, observacao: emb.observacao || null }),
    onSuccess: () => { setEmb({ ...emb, valor: '', observacao: '' }); qc.invalidateQueries({ queryKey: ['embalagem'] }); qc.invalidateQueries({ queryKey: ['margem'] }) },
  })
  const delEmb = useMutation({ mutationFn: (id: number) => api.del(`/embalagem/${id}`), onSuccess: () => qc.invalidateQueries({ queryKey: ['embalagem'] }) })
  const enviarEmb = (e: FormEvent) => { e.preventDefault(); addEmb.mutate() }

  const c = config.data
  const estado = (r: string) => c?.sincronizacoes.find((s) => s.recurso === r)
  const marketplaces = (canais.data ?? []).filter((x) => x.tipo === 'marketplace')

  return (
    <>
      <Titulo sub="Conexão com o Bling, sincronização e parâmetros usados na margem.">Configurações</Titulo>

      {resultado === 'ok' && <div className="mb-4"><Aviso tipo="ok">Bling conectado com sucesso.</Aviso></div>}
      {resultado?.startsWith('erro') && <div className="mb-4"><Aviso tipo="erro">Não foi possível conectar ao Bling ({resultado}). Confira o client id/secret e o link de redirecionamento no app do Bling e tente de novo.</Aviso></div>}

      <div className="grid gap-5 lg:grid-cols-2">
        <Card titulo="Conexão com o Bling">
          {config.isPending && <Carregando />}
          {config.isError && <ErroQuery erro={config.error} />}
          {c && (
            <div className="space-y-4">
              <div className="flex flex-wrap items-center gap-2">
                {c.bling.conectado ? <Badge cor="verde">Conectado</Badge> : <Badge cor="vermelho">Não conectado</Badge>}
                {c.bling.readOnly ? <Badge cor="amarelo" title="BLING_READ_ONLY=true">Somente leitura</Badge> : <Badge cor="azul">Escrita liberada</Badge>}
              </div>
              {c.bling.conectado && <p className="text-sm text-suave">Token válido até {dataHoraBR(c.bling.expiraEm)} (renovado automaticamente).</p>}
              {c.bling.readOnly && <Aviso tipo="alerta">Em modo somente leitura as movimentações de estoque não são enviadas ao Bling. Para liberar, defina <code>BLING_READ_ONLY=false</code> no .env e reinicie a API.</Aviso>}
              <a href="/api/auth/bling/login" className="inline-flex items-center rounded-lg bg-marca-600 px-3.5 py-2 text-sm font-medium text-white hover:bg-marca-700">{c.bling.conectado ? 'Reconectar ao Bling' : 'Conectar ao Bling'}</a>
            </div>
          )}
        </Card>

        <Card titulo="Sincronização" acao={<Botao disabled={!c?.bling.conectado || sincronizar.isPending} onClick={() => sincronizar.mutate('tudo')}>Sincronizar tudo agora</Botao>}>
          <ul className="divide-y divide-borda/70">
            {ORDEM.map((r) => {
              const s = estado(r)
              return (
                <li key={r} className="flex items-center justify-between gap-3 py-2.5 text-sm">
                  <div>
                    <p className="font-medium">{NOMES[r]}</p>
                    <p className="text-xs text-suave">{s?.ultimaExecucaoOk ? `Última: ${dataHoraBR(s.ultimaExecucaoOk)} · ${s.ultimoResumo}` : 'Nunca sincronizado'}</p>
                  </div>
                  <Botao variante="neutro" disabled={!c?.bling.conectado || sincronizar.isPending} onClick={() => sincronizar.mutate(r)}>Sincronizar</Botao>
                </li>
              )
            })}
          </ul>
          {sincronizar.isSuccess && <p className="mt-3 text-sm text-marca-700">Enfileirado. O resultado aparece acima em instantes.</p>}
          {sincronizar.isError && <Aviso tipo="erro">{(sincronizar.error as Error).message}</Aviso>}
          <p className="mt-3 text-xs text-suave">Pedidos são atualizados a cada 10 min, estoque a cada 15 min, produtos a cada hora. Fila de jobs: <a className="underline" href="http://localhost:8080/hangfire" target="_blank" rel="noreferrer">/hangfire</a> (somente neste computador).</p>
        </Card>
      </div>

      <Card className="mt-5" titulo="Taxas estimadas por canal">
        <p className="mb-2 text-sm text-suave">Usadas na margem dos pedidos que ainda não têm relatório importado (aparecem como “estimado”). Pedidos com relatório usam o valor real.</p>
        {marketplaces.map((m) => <Taxas key={m.id + JSON.stringify(m.taxas)} canal={m} />)}
        <div className="mt-3 flex items-center gap-3">
          <Botao variante="neutro" disabled={recalcular.isPending} onClick={() => recalcular.mutate()}>Recalcular pedidos estimados</Botao>
          {recalcular.isSuccess && <span className="text-sm text-suave">{recalcular.data.atualizados} pedido(s) atualizado(s).</span>}
        </div>
      </Card>

      <Card className="mt-5" titulo="Despesas de embalagem">
        <p className="mb-3 text-sm text-suave">O valor do dia é rateado entre os pedidos do dia (do canal escolhido, ou de todos) e entra na margem.</p>
        <form onSubmit={enviarEmb} className="grid items-end gap-3 sm:grid-cols-[9rem_8rem_12rem_1fr_auto]">
          <Campo rotulo="Data"><Entrada type="date" required value={emb.data} max={hoje} onChange={(e) => setEmb({ ...emb, data: e.target.value })} /></Campo>
          <Campo rotulo="Valor (R$)"><Entrada type="number" required min={0.01} step="0.01" value={emb.valor} onChange={(e) => setEmb({ ...emb, valor: e.target.value })} /></Campo>
          <Campo rotulo="Canal">
            <select className="w-full rounded-lg border border-borda bg-white px-3 py-2 text-sm" value={emb.canalId} onChange={(e) => setEmb({ ...emb, canalId: e.target.value })}>
              <option value="">Todos os canais</option>{canais.data?.map((x) => <option key={x.id} value={x.id}>{x.nome}</option>)}
            </select>
          </Campo>
          <Campo rotulo="Observação"><Entrada value={emb.observacao} onChange={(e) => setEmb({ ...emb, observacao: e.target.value })} /></Campo>
          <Botao type="submit" disabled={addEmb.isPending}>Adicionar</Botao>
        </form>
        {addEmb.isError && <div className="mt-3"><Aviso tipo="erro">{(addEmb.error as Error).message}</Aviso></div>}
        <ul className="mt-4 divide-y divide-borda/70 text-sm">
          {embalagens.data?.slice(0, 8).map((e) => (
            <li key={e.id} className="flex items-center justify-between py-2">
              <span>{e.data.split('-').reverse().join('/')} · <strong>{moeda(e.valor)}</strong> <span className="text-suave">{e.observacao}</span></span>
              <button type="button" className="text-red-700 hover:underline" onClick={() => delEmb.mutate(e.id)}>Remover</button>
            </li>
          ))}
          {embalagens.data?.length === 0 && <li className="py-2 text-suave">Nenhuma despesa de embalagem neste mês.</li>}
        </ul>
      </Card>
    </>
  )
}
