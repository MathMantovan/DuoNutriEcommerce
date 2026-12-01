import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { ProdutoPicker } from '@/compartilhado/componentes/ProdutoPicker'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Selecao, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR, hojeISO, moeda, somarDias } from '@/compartilhado/lib/format'
import type { Canal, Pagina, ProdutoBusca } from '@/compartilhado/lib/tipos'
import type { PedidoLista } from '@/modulos/vendas/tipos'

interface ItemForm { produto: ProdutoBusca | null; quantidade: string; valor: string }
const itemVazio = (): ItemForm => ({ produto: null, quantidade: '1', valor: '' })
const PAGAMENTOS = ['Pix', 'Dinheiro', 'Cartão de crédito', 'Cartão de débito', 'Transferência', 'Outro']

export default function VendasDiretas() {
  const qc = useQueryClient()
  const [data, setData] = useState(hojeISO())
  const [cliente, setCliente] = useState('')
  const [pagamento, setPagamento] = useState('Pix')
  const [pago, setPago] = useState(true)
  const [desconto, setDesconto] = useState('')
  const [frete, setFrete] = useState('')
  const [obs, setObs] = useState('')
  const [itens, setItens] = useState<ItemForm[]>([itemVazio()])
  const [ok, setOk] = useState<string | null>(null)

  const canais = useQuery({ queryKey: ['canais'], queryFn: () => api.get<Canal[]>('/admin/vendas/canais') })
  const canalDireta = canais.data?.find((c) => c.tipo === 'direta')
  const hoje = hojeISO()
  const lista = useQuery({
    queryKey: ['vendas-diretas', canalDireta?.id],
    enabled: !!canalDireta,
    queryFn: () => api.get<Pagina<PedidoLista>>('/admin/vendas/pedidos', { de: somarDias(hoje, -90), ate: hoje, canal: canalDireta!.id, pagina: 1, tamanho: 20 }),
  })

  const subtotal = itens.reduce((s, i) => s + (Number(i.quantidade) || 0) * (Number(i.valor) || 0), 0)
  const total = subtotal - (Number(desconto) || 0) + (Number(frete) || 0)

  const atualizarItem = (idx: number, p: Partial<ItemForm>) => setItens((l) => l.map((x, i) => (i === idx ? { ...x, ...p } : x)))

  const criar = useMutation({
    mutationFn: () =>
      api.post('/admin/vendas/diretas', {
        data, cliente: cliente || null, formaPagamento: pagamento, pago, desconto: Number(desconto) || 0, frete: Number(frete) || 0, observacao: obs || null,
        itens: itens.filter((i) => i.produto).map((i) => ({ produtoId: i.produto!.id, quantidade: Number(i.quantidade), valorUnitario: Number(i.valor) })),
      }),
    onSuccess: () => {
      setOk('Venda registrada: entrada no caixa lançada e baixa de estoque criada.')
      setItens([itemVazio()]); setCliente(''); setDesconto(''); setFrete(''); setObs('')
      for (const k of ['vendas-diretas', 'estoque', 'movs', 'financeiro', 'resumo', 'pedidos']) qc.invalidateQueries({ queryKey: [k] })
    },
  })
  const cancelar = useMutation({
    mutationFn: (id: number) => api.post(`/admin/vendas/diretas/${id}/cancelar`),
    onSuccess: () => { for (const k of ['vendas-diretas', 'estoque', 'movs', 'financeiro', 'resumo', 'pedidos']) qc.invalidateQueries({ queryKey: [k] }) },
  })

  const enviar = (e: FormEvent) => { e.preventDefault(); setOk(null); criar.mutate() }
  const valido = itens.some((i) => i.produto) && itens.every((i) => !i.produto || (Number(i.quantidade) > 0 && i.valor !== ''))

  return (
    <>
      <Titulo sub="Vendas por WhatsApp ou balcão não existem no Bling: registre aqui.">Vendas diretas</Titulo>
      <div className="grid gap-5 lg:grid-cols-5">
        <Card titulo="Nova venda" className="lg:col-span-3 self-start">
          <form onSubmit={enviar} className="space-y-4">
            <div className="grid gap-3 sm:grid-cols-3">
              <Campo rotulo="Data"><Entrada type="date" value={data} max={hoje} onChange={(e) => setData(e.target.value)} required /></Campo>
              <Campo rotulo="Cliente"><Entrada value={cliente} onChange={(e) => setCliente(e.target.value)} placeholder="Nome ou telefone" /></Campo>
              <Campo rotulo="Pagamento"><Selecao value={pagamento} onChange={(e) => setPagamento(e.target.value)}>{PAGAMENTOS.map((p) => <option key={p}>{p}</option>)}</Selecao></Campo>
            </div>

            <div className="space-y-3">
              {itens.map((it, idx) => (
                <div key={idx} className="rounded-lg border border-borda p-3">
                  <Campo rotulo={`Item ${idx + 1}`}><ProdutoPicker valor={it.produto} onChange={(p) => atualizarItem(idx, { produto: p })} /></Campo>
                  <div className="mt-2 grid grid-cols-2 gap-3">
                    <Campo rotulo="Quantidade"><Entrada type="number" min={1} step="any" value={it.quantidade} onChange={(e) => atualizarItem(idx, { quantidade: e.target.value })} /></Campo>
                    <Campo rotulo="Valor unitário (R$)"><Entrada type="number" min={0} step="0.01" value={it.valor} onChange={(e) => atualizarItem(idx, { valor: e.target.value })} /></Campo>
                  </div>
                  {itens.length > 1 && <button type="button" className="mt-2 text-sm text-red-700 hover:underline" onClick={() => setItens((l) => l.filter((_, i) => i !== idx))}>Remover item</button>}
                </div>
              ))}
              <Botao variante="neutro" onClick={() => setItens((l) => [...l, itemVazio()])}>+ Adicionar item</Botao>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <Campo rotulo="Desconto (R$)"><Entrada type="number" min={0} step="0.01" value={desconto} onChange={(e) => setDesconto(e.target.value)} /></Campo>
              <Campo rotulo="Frete cobrado (R$)"><Entrada type="number" min={0} step="0.01" value={frete} onChange={(e) => setFrete(e.target.value)} /></Campo>
            </div>
            <Campo rotulo="Observação"><Entrada value={obs} onChange={(e) => setObs(e.target.value)} /></Campo>
            <label className="flex items-center gap-2 text-sm"><input type="checkbox" className="size-4 accent-marca-600" checked={pago} onChange={(e) => setPago(e.target.checked)} /> Já foi pago</label>

            <div className="flex items-center justify-between rounded-lg bg-slate-50 px-4 py-3 text-sm">
              <span className="text-suave">Total da venda</span>
              <strong className="num text-lg">{moeda(total)}</strong>
            </div>
            {criar.isError && <Aviso tipo="erro">{(criar.error as Error).message}</Aviso>}
            {ok && <Aviso tipo="ok">{ok}</Aviso>}
            <Botao type="submit" disabled={!valido || criar.isPending} className="w-full">{criar.isPending ? 'Salvando…' : 'Registrar venda'}</Botao>
          </form>
        </Card>

        <Card titulo="Últimas vendas diretas" className="lg:col-span-2 self-start">
          {lista.isPending && <Carregando />}
          {lista.isError && <ErroQuery erro={lista.error} />}
          {cancelar.isError && <Aviso tipo="erro">{(cancelar.error as Error).message}</Aviso>}
          {lista.data && (
            <Tabela
              dados={lista.data.itens}
              vazio="Nenhuma venda direta registrada."
              colunas={[
                { accessorKey: 'data', header: 'Data', cell: (c) => dataHoraBR(c.getValue<string>()).slice(0, 10) },
                { accessorKey: 'cliente', header: 'Cliente', cell: (c) => c.getValue<string | null>() ?? '–' },
                { accessorKey: 'receita', header: 'Valor', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
                { accessorKey: 'situacao', header: '', cell: (c) => /cancel/i.test(c.getValue<string>()) ? <Badge cor="vermelho">Cancelada</Badge> : <button type="button" className="text-sm text-red-700 hover:underline" onClick={() => { if (confirm('Cancelar esta venda? O estoque será devolvido.')) cancelar.mutate(c.row.original.id) }}>Cancelar</button> },
              ]}
            />
          )}
        </Card>
      </div>
    </>
  )
}
