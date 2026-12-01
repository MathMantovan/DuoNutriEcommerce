import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { ProdutoPicker } from '@/compartilhado/componentes/ProdutoPicker'
import { Paginacao, Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Selecao, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataHoraBR, moeda, numero } from '@/compartilhado/lib/format'
import type { Pagina, ProdutoBusca } from '@/compartilhado/lib/tipos'
import type { MovimentacaoLista } from '@/modulos/estoque/tipos'

const TIPOS = [
  { id: 'Entrada', rotulo: 'Entrada de mercadoria', dica: 'Soma a quantidade ao saldo do Bling.' },
  { id: 'Saida', rotulo: 'Saída', dica: 'Subtrai a quantidade do saldo (perda, uso interno).' },
  { id: 'Ajuste', rotulo: 'Ajuste (balanço)', dica: 'A quantidade informada passa a ser o novo saldo.' },
] as const

const BADGE_STATUS = { Pendente: 'amarelo', Ok: 'verde', Erro: 'vermelho' } as const

export default function Movimentacoes() {
  const qc = useQueryClient()
  const [pagina, setPagina] = useState(1)
  const [produto, setProduto] = useState<ProdutoBusca | null>(null)
  const [tipo, setTipo] = useState<(typeof TIPOS)[number]['id']>('Entrada')
  const [quantidade, setQuantidade] = useState('')
  const [custo, setCusto] = useState('')
  const [atualizarCusto, setAtualizarCusto] = useState(true)
  const [obs, setObs] = useState('')
  const [ok, setOk] = useState<string | null>(null)

  const modo = useQuery({ queryKey: ['mov-modo'], queryFn: () => api.get<{ somenteLeitura: boolean }>('/admin/estoque/movimentacoes/modo') })
  const hist = useQuery({ queryKey: ['movs', pagina], queryFn: () => api.get<Pagina<MovimentacaoLista>>('/admin/estoque/movimentacoes', { pagina, tamanho: 15 }), refetchInterval: 15_000 })

  const criar = useMutation({
    mutationFn: () =>
      api.post<{ id: number; somenteLeitura: boolean }>('/admin/estoque/movimentacoes', {
        produtoId: produto!.id, tipo, quantidade: Number(quantidade.replace(',', '.')),
        custoUnitario: custo ? Number(custo.replace(',', '.')) : null, observacao: obs || null,
        atualizarCusto: tipo === 'Entrada' && !!custo && atualizarCusto,
      }),
    onSuccess: (r) => {
      setOk(r.somenteLeitura ? 'Movimentação salva. Modo somente leitura: ela NÃO foi enviada ao Bling.' : 'Movimentação salva e enviada para a fila do Bling.')
      setProduto(null); setQuantidade(''); setCusto(''); setObs('')
      qc.invalidateQueries({ queryKey: ['movs'] }); qc.invalidateQueries({ queryKey: ['estoque'] }); qc.invalidateQueries({ queryKey: ['financeiro'] })
    },
  })

  const enviar = (e: FormEvent) => { e.preventDefault(); setOk(null); if (produto) criar.mutate() }
  const reenviar = useMutation({ mutationFn: (id: number) => api.post(`/admin/estoque/movimentacoes/${id}/reenviar`), onSuccess: () => qc.invalidateQueries({ queryKey: ['movs'] }) })

  return (
    <>
      <Titulo sub="Entradas de mercadoria e ajustes. O Bling continua sendo a fonte única do estoque.">Movimentações</Titulo>

      {modo.data?.somenteLeitura && (
        <div className="mb-4"><Aviso tipo="alerta"><strong>Modo somente leitura (BLING_READ_ONLY=true).</strong> As movimentações são salvas aqui, mas não são enviadas ao Bling e ficam como “Pendente”. O Bling não tem ambiente de testes, por isso a escrita só deve ser liberada depois de validar a conexão.</Aviso></div>
      )}

      <div className="grid gap-5 lg:grid-cols-5">
        <Card titulo="Nova movimentação" className="lg:col-span-2 self-start">
          <form onSubmit={enviar} className="space-y-4">
            <Campo rotulo="Produto"><ProdutoPicker valor={produto} onChange={setProduto} /></Campo>
            <Campo rotulo="Tipo" dica={TIPOS.find((t) => t.id === tipo)?.dica}>
              <Selecao value={tipo} onChange={(e) => setTipo(e.target.value as typeof tipo)}>
                {TIPOS.map((t) => <option key={t.id} value={t.id}>{t.rotulo}</option>)}
              </Selecao>
            </Campo>
            <div className="grid grid-cols-2 gap-3">
              <Campo rotulo={tipo === 'Ajuste' ? 'Novo saldo' : 'Quantidade'}>
                <Entrada type="number" min={tipo === 'Ajuste' ? 0 : 0.001} step="any" required value={quantidade} onChange={(e) => setQuantidade(e.target.value)} />
              </Campo>
              {tipo === 'Entrada' && (
                <Campo rotulo="Custo unitário (R$)">
                  <Entrada type="number" min={0} step="0.01" value={custo} onChange={(e) => setCusto(e.target.value)} />
                </Campo>
              )}
            </div>
            {tipo === 'Entrada' && custo && (
              <label className="flex items-start gap-2 text-sm">
                <input type="checkbox" className="mt-0.5 size-4 accent-marca-600" checked={atualizarCusto} onChange={(e) => setAtualizarCusto(e.target.checked)} />
                <span>Atualizar o custo do produto para {moeda(Number(custo))}<br /><span className="text-suave">Também lança a compra ({moeda(Number(custo) * Number(quantidade || 0))}) como saída no Financeiro.</span></span>
              </label>
            )}
            <Campo rotulo="Observação"><Entrada value={obs} onChange={(e) => setObs(e.target.value)} placeholder="Ex.: NF 1234, fornecedor X" /></Campo>
            {criar.isError && <Aviso tipo="erro">{(criar.error as Error).message}</Aviso>}
            {ok && <Aviso tipo="ok">{ok}</Aviso>}
            <Botao type="submit" disabled={!produto || criar.isPending} className="w-full">{criar.isPending ? 'Salvando…' : 'Registrar movimentação'}</Botao>
          </form>
        </Card>

        <Card titulo="Histórico" className="lg:col-span-3">
          {hist.isPending && <Carregando />}
          {hist.isError && <ErroQuery erro={hist.error} />}
          {hist.data && (
            <>
              <Tabela
                dados={hist.data.itens}
                vazio="Nenhuma movimentação registrada ainda."
                colunas={[
                  { accessorKey: 'criadoEm', header: 'Quando', cell: (c) => dataHoraBR(c.getValue<string>()) },
                  { accessorKey: 'produto', header: 'Produto', cell: (c) => <span className="block max-w-52 truncate" title={c.getValue<string>()}>{c.row.original.sku} · {c.getValue<string>()}</span> },
                  { accessorKey: 'tipo', header: 'Tipo', cell: (c) => c.getValue<string>() === 'Saida' ? 'Saída' : c.getValue<string>() },
                  { accessorKey: 'quantidade', header: 'Qtd', meta: { num: true }, cell: (c) => numero(c.getValue<number>()) },
                  { accessorKey: 'status', header: 'Bling', cell: (c) => { const s = c.getValue<MovimentacaoLista['status']>(); return <span title={c.row.original.erro ?? undefined}><Badge cor={BADGE_STATUS[s]}>{s === 'Ok' ? 'Enviado' : s === 'Erro' ? 'Erro' : 'Pendente'}</Badge></span> } },
                  { id: 'acao', header: '', enableSorting: false, cell: (c) => c.row.original.status === 'Erro' && !modo.data?.somenteLeitura ? <button type="button" className="text-sm font-medium text-marca-700 hover:underline" onClick={() => reenviar.mutate(c.row.original.id)}>Reenviar</button> : null },
                ]}
              />
              <Paginacao pagina={pagina} total={hist.data.total} tamanho={15} onMudar={setPagina} />
            </>
          )}
        </Card>
      </div>
    </>
  )
}
