import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Aviso, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Titulo, Vazio } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import type { Canal } from '@/compartilhado/lib/tipos'

function Taxas({ canal }: { canal: Canal }) {
  const qc = useQueryClient()
  const [v, setV] = useState({
    comissaoPct: String(canal.taxas?.comissaoPct ?? 0),
    taxaFixa: String(canal.taxas?.taxaFixa ?? 0),
    impostoPct: String(canal.taxas?.impostoPct ?? 0),
    porItem: canal.taxas?.taxaFixaPorItem ?? false,
  })
  const salvar = useMutation({
    mutationFn: () =>
      api.put(`/admin/vendas/canais/${canal.id}/taxas`, {
        comissaoPct: Number(v.comissaoPct),
        taxaFixa: Number(v.taxaFixa),
        impostoPct: Number(v.impostoPct),
        taxaFixaPorItem: v.porItem,
      }),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['canais'] }),
  })
  return (
    <div className="grid items-end gap-3 border-b border-borda/70 py-3 last:border-0 sm:grid-cols-[1fr_repeat(2,7rem)_auto_7rem_auto]">
      <span className="text-sm font-medium">{canal.nome}</span>
      <Campo rotulo="Comissão (%)">
        <Entrada type="number" min={0} max={100} step="0.01" value={v.comissaoPct} onChange={(e) => setV({ ...v, comissaoPct: e.target.value })} />
      </Campo>
      <Campo rotulo="Taxa fixa (R$)">
        <Entrada type="number" min={0} step="0.01" value={v.taxaFixa} onChange={(e) => setV({ ...v, taxaFixa: e.target.value })} />
      </Campo>
      <label className="flex items-center gap-1.5 pb-2 text-xs text-suave">
        <input type="checkbox" checked={v.porItem} onChange={(e) => setV({ ...v, porItem: e.target.checked })} />
        fixa por item
      </label>
      <Campo rotulo="Imposto (%)">
        <Entrada type="number" min={0} max={100} step="0.01" value={v.impostoPct} onChange={(e) => setV({ ...v, impostoPct: e.target.value })} />
      </Campo>
      <Botao variante="neutro" disabled={salvar.isPending} onClick={() => salvar.mutate()}>
        {salvar.isSuccess ? 'Salvo' : 'Salvar'}
      </Botao>
    </div>
  )
}

export default function Canais() {
  const qc = useQueryClient()
  const canais = useQuery({ queryKey: ['canais'], queryFn: () => api.get<Canal[]>('/admin/vendas/canais') })
  // Vendas define a taxa; recalcular os pedidos ja gravados e do Financeiro. O botao e a passagem entre
  // os dois: mudar a taxa sem recalcular deixa a margem antiga no lugar.
  const recalcular = useMutation({
    mutationFn: () => api.post<{ atualizados: number }>('/admin/financeiro/recalcular-estimados'),
    onSuccess: () => qc.invalidateQueries(),
  })

  const marketplaces = (canais.data ?? []).filter((x) => x.tipo === 'marketplace')

  return (
    <>
      <Titulo sub="Comissão, taxa fixa e imposto de cada marketplace. É o que a margem usa enquanto o relatório do canal não foi importado.">
        Canais
      </Titulo>

      <Card titulo="Taxas estimadas por canal">
        {canais.isPending && <Carregando />}
        {canais.isError && <ErroQuery erro={canais.error} />}
        {canais.data && (
          <>
            <p className="mb-2 max-w-[70ch] text-sm text-suave">
              Pedido sem relatório importado aparece como <strong>estimado</strong> e usa estes percentuais. Com relatório, a margem passa a usar a taxa real
              cobrada pelo canal.
            </p>
            {marketplaces.length === 0 ? (
              <Vazio>Nenhum marketplace cadastrado. Os canais chegam do Bling na sincronização.</Vazio>
            ) : (
              marketplaces.map((m) => <Taxas key={m.id + JSON.stringify(m.taxas)} canal={m} />)
            )}
            <div className="mt-4 flex flex-wrap items-center gap-3">
              <Botao variante="neutro" disabled={recalcular.isPending} onClick={() => recalcular.mutate()}>
                {recalcular.isPending ? 'Recalculando…' : 'Recalcular pedidos estimados'}
              </Botao>
              {recalcular.isSuccess && <span className="num text-sm text-suave">{recalcular.data.atualizados} pedido(s) atualizado(s).</span>}
            </div>
            {recalcular.isError && (
              <div className="mt-3">
                <Aviso tipo="erro">{(recalcular.error as Error).message}</Aviso>
              </div>
            )}
          </>
        )}
      </Card>
    </>
  )
}
