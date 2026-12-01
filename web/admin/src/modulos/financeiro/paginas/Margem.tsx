import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { SeletorPeriodo, useIntervalo } from '@/compartilhado/componentes/Periodo'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Badge, Card, Carregando, ErroQuery, Titulo, cx } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { corCanal, moeda, percentual } from '@/compartilhado/lib/format'
import type { MargemLinha } from '@/modulos/financeiro/tipos'

const BADGE_ORIGEM = { real: 'verde', estimado: 'amarelo', misto: 'azul' } as const

export default function Margem() {
  const [iv, setIv] = useIntervalo('30d')
  const [agrup, setAgrup] = useState<'canal' | 'produto'>('canal')
  const q = { de: iv.de, ate: iv.ate, agrupamento: agrup }
  const dados = useQuery({ queryKey: ['margem', q], queryFn: () => api.get<MargemLinha[]>('/admin/financeiro/margem', q) })
  const incompletas = dados.data?.filter((l) => l.incompleta).length ?? 0

  return (
    <>
      <Titulo sub="Receita − taxas do marketplace − frete − impostos − embalagem − custo da mercadoria." acao={<SeletorPeriodo valor={iv} onChange={setIv} />}>Margem</Titulo>

      <div className="mb-4 inline-flex rounded-lg border border-borda bg-white p-0.5">
        {(['canal', 'produto'] as const).map((a) => (
          <button key={a} type="button" onClick={() => setAgrup(a)} className={cx('rounded-md px-3.5 py-1.5 text-sm font-medium', agrup === a ? 'bg-marca-600 text-white' : 'text-suave hover:text-tinta')}>
            Por {a}
          </button>
        ))}
      </div>

      {incompletas > 0 && <div className="mb-4"><Aviso tipo="alerta">{incompletas} linha(s) com <strong>margem incompleta</strong>: há produtos sem custo cadastrado. Cadastre em Estoque → Custo unit.</Aviso></div>}

      <Card>
        {dados.isPending && <Carregando />}
        {dados.isError && <ErroQuery erro={dados.error} />}
        {dados.data && (
          <Tabela
            dados={dados.data}
            vazio="Sem vendas no período."
            tamanhoInicial={[{ id: 'receita', desc: true }]}
            colunas={[
              { accessorKey: 'chave', header: agrup === 'canal' ? 'Canal' : 'Produto', cell: (c) => agrup === 'canal'
                ? <span className="inline-flex items-center gap-2"><span className="size-2.5 rounded-full" style={{ background: corCanal(c.getValue<string>()) }} />{c.getValue<string>()}</span>
                : <span className="block max-w-72 truncate" title={c.getValue<string>()}>{c.getValue<string>()}</span> },
              { accessorKey: 'receita', header: 'Receita', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'taxas', header: 'Taxas e custos de venda', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'custo', header: 'Custo mercadoria', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
              { accessorKey: 'margem', header: 'Margem', meta: { num: true }, cell: (c) => <strong className={c.getValue<number>() < 0 ? 'text-red-700' : ''}>{moeda(c.getValue<number>())}</strong> },
              { accessorKey: 'margemPct', header: '%', meta: { num: true }, sortUndefined: 'last', cell: (c) => percentual(c.getValue<number | null>()) },
              { accessorKey: 'origem', header: 'Taxas', cell: (c) => <Badge cor={BADGE_ORIGEM[c.getValue<keyof typeof BADGE_ORIGEM>()] ?? 'cinza'} title="real = vindas do Bling/relatório; estimado = % cadastrado por canal">{c.getValue<string>()}</Badge> },
              { accessorKey: 'incompleta', header: 'Custo', cell: (c) => c.getValue<boolean>() ? <Badge cor="amarelo" title="Há produto sem custo cadastrado">incompleta</Badge> : <Badge cor="verde">completo</Badge> },
            ]}
          />
        )}
      </Card>
    </>
  )
}
