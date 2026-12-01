import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { SeletorPeriodo, useIntervalo } from '@/compartilhado/componentes/Periodo'
import { Paginacao, Tabela } from '@/compartilhado/componentes/Tabela'
import { Badge, Card, Carregando, ErroQuery, Selecao, Titulo } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { corCanal, dataHoraBR, moeda } from '@/compartilhado/lib/format'
import type { Canal, Pagina } from '@/compartilhado/lib/tipos'
import type { PedidoLista } from '@/modulos/vendas/tipos'

export default function Pedidos() {
  const [iv, setIv] = useIntervalo('30d')
  const [canal, setCanal] = useState('')
  const [situacao, setSituacao] = useState('')
  const [pagina, setPagina] = useState(1)

  const canais = useQuery({ queryKey: ['canais'], queryFn: () => api.get<Canal[]>('/admin/vendas/canais') })
  const situacoes = useQuery({ queryKey: ['situacoes'], queryFn: () => api.get<string[]>('/admin/vendas/pedidos/situacoes') })
  const q = { de: iv.de, ate: iv.ate, canal, situacao, pagina, tamanho: 25 }
  const lista = useQuery({ queryKey: ['pedidos', q], queryFn: () => api.get<Pagina<PedidoLista>>('/admin/vendas/pedidos', q) })

  const refil = <T,>(f: (v: T) => void) => (v: T) => { f(v); setPagina(1) }

  return (
    <>
      <Titulo sub="Pedidos cancelados aparecem aqui, mas ficam fora dos totais de venda." acao={<SeletorPeriodo valor={iv} onChange={refil(setIv)} />}>Pedidos</Titulo>
      <div className="mb-4 flex flex-wrap gap-3">
        <Selecao value={canal} onChange={(e) => refil(setCanal)(e.target.value)} className="max-w-48" aria-label="Canal">
          <option value="">Todos os canais</option>
          {canais.data?.map((c) => <option key={c.id} value={c.id}>{c.nome}</option>)}
        </Selecao>
        <Selecao value={situacao} onChange={(e) => refil(setSituacao)(e.target.value)} className="max-w-48" aria-label="Situação">
          <option value="">Todas as situações</option>
          {situacoes.data?.map((s) => <option key={s}>{s}</option>)}
        </Selecao>
      </div>
      <Card>
        {lista.isPending && <Carregando />}
        {lista.isError && <ErroQuery erro={lista.error} />}
        {lista.data && (
          <>
            <Tabela
              dados={lista.data.itens}
              vazio="Nenhum pedido encontrado com esses filtros."
              colunas={[
                { accessorKey: 'data', header: 'Data', cell: (c) => dataHoraBR(c.getValue<string>()) },
                { accessorKey: 'numero', header: 'Pedido', cell: (c) => c.getValue<string | null>() ?? '–' },
                { accessorKey: 'numeroLoja', header: 'Nº no canal', cell: (c) => <span className="text-suave">{c.getValue<string | null>() ?? '–'}</span> },
                { accessorKey: 'canal', header: 'Canal', cell: (c) => <span className="inline-flex items-center gap-2"><span className="size-2.5 rounded-full" style={{ background: corCanal(c.getValue<string>()) }} />{c.getValue<string>()}</span> },
                { accessorKey: 'cliente', header: 'Cliente', cell: (c) => c.getValue<string | null>() ?? '–' },
                { accessorKey: 'situacao', header: 'Situação', cell: (c) => { const s = c.getValue<string>(); return <Badge cor={/cancel/i.test(s) ? 'vermelho' : /atendido|conclu/i.test(s) ? 'verde' : 'cinza'}>{s}</Badge> } },
                { accessorKey: 'receita', header: 'Valor (produtos)', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              ]}
            />
            <Paginacao pagina={pagina} total={lista.data.total} tamanho={25} onMudar={setPagina} />
          </>
        )}
      </Card>
    </>
  )
}
