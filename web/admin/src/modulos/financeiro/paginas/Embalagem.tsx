import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Aviso, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Selecao, Titulo, Vazio } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataBR, hojeISO, moeda } from '@/compartilhado/lib/format'
import type { Canal } from '@/compartilhado/lib/tipos'
import type { Embalagem as EmbalagemCusto } from '../tipos'

export default function Embalagem() {
  const qc = useQueryClient()
  const hoje = hojeISO()
  const canais = useQuery({ queryKey: ['canais'], queryFn: () => api.get<Canal[]>('/admin/vendas/canais') })
  const lista = useQuery({
    queryKey: ['embalagem'],
    queryFn: () => api.get<EmbalagemCusto[]>('/admin/financeiro/embalagem', { de: hoje.slice(0, 8) + '01', ate: hoje }),
  })

  const [f, setF] = useState({ data: hoje, valor: '', canalId: '', observacao: '' })
  const adicionar = useMutation({
    mutationFn: () =>
      api.post('/admin/financeiro/embalagem', {
        data: f.data,
        valor: Number(f.valor),
        canalId: f.canalId ? Number(f.canalId) : null,
        observacao: f.observacao || null,
      }),
    onSuccess: () => {
      setF({ ...f, valor: '', observacao: '' })
      qc.invalidateQueries({ queryKey: ['embalagem'] })
      qc.invalidateQueries({ queryKey: ['margem'] })
    },
  })
  const remover = useMutation({
    mutationFn: (id: number) => api.del(`/admin/financeiro/embalagem/${id}`),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['embalagem'] })
      qc.invalidateQueries({ queryKey: ['margem'] })
    },
  })
  const enviar = (e: FormEvent) => {
    e.preventDefault()
    adicionar.mutate()
  }

  return (
    <>
      <Titulo sub="Custo que não vem de pedido. O valor do dia é rateado entre os pedidos daquele dia e entra na margem.">Embalagem</Titulo>

      <Card titulo="Lançar despesa do dia">
        <form onSubmit={enviar} className="grid items-end gap-3 sm:grid-cols-[9rem_8rem_12rem_1fr_auto]">
          <Campo rotulo="Data">
            <Entrada type="date" required value={f.data} max={hoje} onChange={(e) => setF({ ...f, data: e.target.value })} />
          </Campo>
          <Campo rotulo="Valor (R$)">
            <Entrada type="number" required min={0.01} step="0.01" value={f.valor} onChange={(e) => setF({ ...f, valor: e.target.value })} />
          </Campo>
          <Campo rotulo="Canal" dica="Em branco rateia entre todos">
            <Selecao value={f.canalId} onChange={(e) => setF({ ...f, canalId: e.target.value })}>
              <option value="">Todos os canais</option>
              {canais.data?.map((x) => (
                <option key={x.id} value={x.id}>
                  {x.nome}
                </option>
              ))}
            </Selecao>
          </Campo>
          <Campo rotulo="Observação">
            <Entrada value={f.observacao} onChange={(e) => setF({ ...f, observacao: e.target.value })} />
          </Campo>
          <Botao type="submit" disabled={adicionar.isPending}>
            {adicionar.isPending ? 'Salvando…' : 'Adicionar'}
          </Botao>
        </form>
        {adicionar.isError && (
          <div className="mt-3">
            <Aviso tipo="erro">{(adicionar.error as Error).message}</Aviso>
          </div>
        )}
      </Card>

      <Card className="mt-5" titulo="Lançado neste mês">
        {lista.isPending && <Carregando />}
        {lista.isError && <ErroQuery erro={lista.error} />}
        {lista.data?.length === 0 && <Vazio>Nenhuma despesa de embalagem neste mês.</Vazio>}
        {!!lista.data?.length && (
          <ul className="divide-y divide-borda/70 text-sm">
            {lista.data.map((e) => (
              <li key={e.id} className="flex items-center justify-between gap-3 py-2">
                <span>
                  {dataBR(e.data)} · <strong className="num">{moeda(e.valor)}</strong>
                  {e.observacao && <span className="text-suave"> · {e.observacao}</span>}
                </span>
                <button
                  type="button"
                  className="rounded px-1 font-medium text-red-700 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-red-600"
                  onClick={() => remover.mutate(e.id)}
                >
                  Remover
                </button>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </>
  )
}
