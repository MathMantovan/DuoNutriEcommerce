import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { SeletorPeriodo, useIntervalo } from '@/compartilhado/componentes/Periodo'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Card, Carregando, ErroQuery, Titulo, cx } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { corCanal, dataBR, moeda, percentual } from '@/compartilhado/lib/format'
import type { MargemLinha, PedidoMargemLinha } from '../tipos'

const BADGE_ORIGEM = { real: 'verde', estimado: 'amarelo', misto: 'azul' } as const
const AGRUPAMENTOS = ['canal', 'produto', 'pedido'] as const
type Agrupamento = (typeof AGRUPAMENTOS)[number]

const Origem = (v: string) => (
  <Badge cor={BADGE_ORIGEM[v as keyof typeof BADGE_ORIGEM] ?? 'cinza'} title="real = vindas do Bling/relatório; estimado = % cadastrado por canal">
    {v}
  </Badge>
)
const Incompleta = (v: boolean) =>
  v ? <Badge cor="amarelo" title="Há produto sem custo no Bling">incompleta</Badge> : <Badge cor="verde">completo</Badge>
const Canal = (nome: string) => (
  <span className="inline-flex items-center gap-2">
    <span className="size-2.5 rounded-full" style={{ background: corCanal(nome) }} />
    {nome}
  </span>
)

export default function Margem() {
  const [iv, setIv] = useIntervalo('30d')
  const [agrup, setAgrup] = useState<Agrupamento>('canal')
  const q = { de: iv.de, ate: iv.ate, agrupamento: agrup }
  const porPedido = agrup === 'pedido'

  const agregado = useQuery({
    queryKey: ['margem', 'agregado', q],
    queryFn: () => api.get<MargemLinha[]>('/admin/financeiro/margem', q),
    enabled: !porPedido,
  })
  const pedidos = useQuery({
    queryKey: ['margem', 'pedido', q],
    queryFn: () => api.get<PedidoMargemLinha[]>('/admin/financeiro/margem', q),
    enabled: porPedido,
  })
  const consulta = porPedido ? pedidos : agregado
  const incompletas = (porPedido ? pedidos.data : agregado.data)?.filter((l) => l.incompleta).length ?? 0

  return (
    <>
      <Titulo
        sub="Receita − taxas do marketplace − frete − impostos − embalagem − custo da mercadoria."
        acao={<SeletorPeriodo valor={iv} onChange={setIv} />}
      >
        Margem
      </Titulo>

      <div className="mb-4 inline-flex rounded-lg border border-borda bg-white p-0.5">
        {AGRUPAMENTOS.map((a) => (
          <button
            key={a}
            type="button"
            aria-pressed={agrup === a}
            onClick={() => setAgrup(a)}
            className={cx(
              'rounded-md px-3.5 py-1.5 text-sm font-medium transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-marca-600',
              agrup === a ? 'bg-marca-600 text-white' : 'text-slate-600 hover:text-tinta',
            )}
          >
            Por {a}
          </button>
        ))}
      </div>

      {incompletas > 0 && (
        <div className="mb-4">
          <Aviso tipo="alerta">
            {incompletas} linha(s) com <strong>margem incompleta</strong>: há produtos sem preço de custo no Bling.
            Preencha lá e sincronize em Sistema › Sincronização.
          </Aviso>
        </div>
      )}

      {porPedido && (
        <div className="mb-4">
          <Aviso tipo="info">
            O custo de embalagem do dia é dividido por igual entre os pedidos daquele dia. Por isso pedidos do mesmo
            dia mostram o mesmo valor na coluna Embalagem.
          </Aviso>
        </div>
      )}

      <Card>
        {consulta.isPending && <Carregando />}
        {consulta.isError && <ErroQuery erro={consulta.error} />}

        {!porPedido && agregado.data && (
          <Tabela
            dados={agregado.data}
            vazio="Sem vendas no período."
            tamanhoInicial={[{ id: 'receita', desc: true }]}
            colunas={[
              {
                accessorKey: 'chave',
                header: agrup === 'canal' ? 'Canal' : 'Produto',
                cell: (c) =>
                  agrup === 'canal' ? (
                    Canal(c.getValue<string>())
                  ) : (
                    <span className="block max-w-72 truncate" title={c.getValue<string>()}>
                      {c.getValue<string>()}
                    </span>
                  ),
              },
              { accessorKey: 'receita', header: 'Receita', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'taxas', header: 'Taxas e custos de venda', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'custo', header: 'Custo mercadoria', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'margem', header: 'Margem', meta: { num: true }, cell: (c) => <strong className={c.getValue<number>() < 0 ? 'text-red-700' : ''}>{moeda(c.getValue<number>())}</strong> },
              { accessorKey: 'margemPct', header: '%', meta: { num: true }, sortUndefined: 'last', cell: (c) => percentual(c.getValue<number | null>()) },
              { accessorKey: 'origem', header: 'Taxas', cell: (c) => Origem(c.getValue<string>()) },
              { accessorKey: 'incompleta', header: 'Custo', cell: (c) => Incompleta(c.getValue<boolean>()) },
            ]}
          />
        )}

        {porPedido && pedidos.data && (
          <Tabela
            dados={pedidos.data}
            vazio="Sem vendas no período."
            tamanhoInicial={[{ id: 'dia', desc: true }]}
            colunas={[
              { accessorKey: 'dia', header: 'Dia', cell: (c) => dataBR(c.getValue<string>()) },
              {
                id: 'itens',
                header: 'Pedido',
                accessorFn: (l) => l.itens.join(', '),
                cell: (c) => {
                  const l = c.row.original
                  const [primeiro, ...resto] = l.itens
                  const codigo = l.numero ?? `#${l.pedidoId}`
                  // Pedido sem item gravado cai no numero, para a linha nunca ficar sem identificacao.
                  if (!primeiro) return <span className="num text-suave">{codigo}</span>
                  return (
                    <span className="flex max-w-64 items-baseline gap-1.5" title={[`Pedido ${codigo}`, ...l.itens].join('\n')}>
                      <span className="truncate">{primeiro}</span>
                      {resto.length > 0 && <span className="num shrink-0 text-xs text-suave">+{resto.length}</span>}
                    </span>
                  )
                },
              },
              { accessorKey: 'canal', header: 'Canal', cell: (c) => Canal(c.getValue<string>()) },
              { accessorKey: 'receita', header: 'Receita', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'taxas', header: 'Taxas e frete', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'embalagem', header: 'Embalagem', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'custo', header: 'Custo mercadoria', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'margem', header: 'Margem', meta: { num: true }, cell: (c) => <strong className={c.getValue<number>() < 0 ? 'text-red-700' : ''}>{moeda(c.getValue<number>())}</strong> },
              { accessorKey: 'margemPct', header: '%', meta: { num: true }, sortUndefined: 'last', cell: (c) => percentual(c.getValue<number | null>()) },
            ]}
          />
        )}
      </Card>
    </>
  )
}
