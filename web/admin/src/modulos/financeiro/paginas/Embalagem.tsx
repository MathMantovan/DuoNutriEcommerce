import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Tabela } from '@/compartilhado/componentes/Tabela'
import { Aviso, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Modal, Selecao, Titulo, Vazio } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { dataBR, hojeISO, moeda, numero } from '@/compartilhado/lib/format'
import type { EmbalagemEstoque, EmbalagemItemLinha, LancamentoDisponivel, PedidoDoDia, UsoLinha } from '../tipos'

const num = (s: string) => Number(s.replace(',', '.')) || 0

export default function Embalagem() {
  const [usoAberto, setUsoAberto] = useState(false)
  const estoque = useQuery({ queryKey: ['embalagem-estoque'], queryFn: () => api.get<EmbalagemEstoque>('/admin/financeiro/embalagem/estoque') })
  const itens = estoque.data?.itens ?? []

  return (
    <>
      <Titulo
        sub="A compra entra pelo Caixa e vira estoque. Só o que é usado no dia entra como custo nos pedidos daquele dia."
        acao={<Botao disabled={itens.length === 0} onClick={() => setUsoAberto(true)}>Lançar uso de embalagem</Botao>}
      >
        Embalagem
      </Titulo>

      <Estoque consulta={estoque} />
      <RegistrarCompra />
      <Usos />

      <Modal largo aberto={usoAberto} titulo="Lançar uso de embalagem" onFechar={() => setUsoAberto(false)}>
        <FormUso itens={itens} aoSalvar={() => setUsoAberto(false)} />
      </Modal>
    </>
  )
}

function Estoque({ consulta }: { consulta: ReturnType<typeof useQuery<EmbalagemEstoque>> }) {
  return (
    <Card titulo="Estoque de embalagens" acao={consulta.data && <span className="num text-sm font-semibold">{moeda(consulta.data.valorTotal)}</span>}>
      {consulta.isPending && <Carregando />}
      {consulta.isError && <ErroQuery erro={consulta.error} />}
      {consulta.data && (
        <Tabela
          dados={consulta.data.itens}
          vazio="Nenhum tipo de embalagem ainda. Registre uma compra abaixo para começar."
          colunas={[
            { accessorKey: 'id', header: 'ID', meta: { num: true }, cell: (c) => <span className="text-suave">{c.getValue<number>()}</span> },
            { accessorKey: 'nome', header: 'Nome' },
            { accessorKey: 'quantidade', header: 'Em estoque', meta: { num: true }, cell: (c) => <strong>{numero(c.getValue<number>())}</strong> },
            { accessorKey: 'valorUnitario', header: 'Valor un.', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
            { accessorKey: 'valorTotal', header: 'Valor total', meta: { num: true }, cell: (c) => moeda(c.getValue<number>()) },
          ]}
        />
      )}
      {!!consulta.data?.itens.length && (
        <p className="mt-3 text-xs text-suave">
          O valor unitário é o custo médio: comprar mais caro depois não reprecifica o que já estava no estoque.
        </p>
      )}
    </Card>
  )
}

type LinhaCompra = { nome: string; quantidade: string; valorUnitario: string }
const LINHA_VAZIA: LinhaCompra = { nome: '', quantidade: '', valorUnitario: '' }

function RegistrarCompra() {
  const qc = useQueryClient()
  const [lancamentoId, setLancamentoId] = useState('')
  const [linhas, setLinhas] = useState<LinhaCompra[]>([{ ...LINHA_VAZIA }])

  const lancamentos = useQuery({
    queryKey: ['embalagem-lancamentos'],
    queryFn: () => api.get<LancamentoDisponivel[]>('/admin/financeiro/embalagem/lancamentos'),
  })

  const salvar = useMutation({
    mutationFn: () =>
      api.post('/admin/financeiro/embalagem/compras', {
        lancamentoId: Number(lancamentoId),
        itens: linhas
          .filter((l) => l.nome.trim() && num(l.quantidade) > 0)
          .map((l) => ({ nome: l.nome.trim(), quantidade: num(l.quantidade), valorUnitario: num(l.valorUnitario) })),
      }),
    onSuccess: () => {
      setLancamentoId('')
      setLinhas([{ ...LINHA_VAZIA }])
      qc.invalidateQueries({ queryKey: ['embalagem-estoque'] })
      qc.invalidateQueries({ queryKey: ['embalagem-lancamentos'] })
      qc.invalidateQueries({ queryKey: ['margem'] })
    },
  })

  const escolhido = lancamentos.data?.find((l) => String(l.id) === lancamentoId)
  const total = linhas.reduce((s, l) => s + num(l.quantidade) * num(l.valorUnitario), 0)
  const resta = escolhido ? escolhido.valor - total : 0
  const passou = !!escolhido && resta < 0

  const mudar = (i: number, campo: keyof LinhaCompra, valor: string) =>
    setLinhas(linhas.map((l, n) => (n === i ? { ...l, [campo]: valor } : l)))

  const enviar = (e: FormEvent) => {
    e.preventDefault()
    salvar.mutate()
  }

  return (
    <Card className="mt-5" titulo="Registrar compra">
      <p className="mb-3 max-w-[70ch] text-sm text-suave">
        Escolha a saída já lançada no Caixa e reparta o valor nos tipos que ela pagou. Só aparecem aqui as saídas na
        categoria <strong>Embalagens e Papelaria</strong> que ainda não foram repartidas.
      </p>

      <div className="mb-4">
        <Aviso tipo="alerta">
          Ao repartir, o lançamento passa a ser a origem desse estoque e fica <strong>travado no Caixa</strong>:
          não dá mais para alterar nem excluir. Confira o valor antes de salvar.
        </Aviso>
      </div>

      {lancamentos.isPending && <Carregando />}
      {lancamentos.isError && <ErroQuery erro={lancamentos.error} />}
      {lancamentos.data?.length === 0 && (
        <Vazio>Nenhuma compra de embalagem pendente. Lance a saída no Caixa primeiro, na categoria Embalagens e Papelaria.</Vazio>
      )}

      {!!lancamentos.data?.length && (
        <form onSubmit={enviar} className="space-y-4">
          <Campo rotulo="Compra lançada no Caixa">
            <Selecao required value={lancamentoId} onChange={(e) => setLancamentoId(e.target.value)}>
              <option value="">Selecione…</option>
              {lancamentos.data.map((l) => (
                <option key={l.id} value={l.id}>
                  {dataBR(l.data)} · {l.descricao} · {moeda(l.valor)}
                </option>
              ))}
            </Selecao>
          </Campo>

          <div className="space-y-2">
            {linhas.map((l, i) => (
              <div key={i} className="grid items-end gap-2 sm:grid-cols-[1fr_7rem_8rem_auto]">
                <Campo rotulo={i === 0 ? 'Tipo de embalagem' : ''}>
                  <Entrada value={l.nome} placeholder="Ex.: Caixa G" onChange={(e) => mudar(i, 'nome', e.target.value)} />
                </Campo>
                <Campo rotulo={i === 0 ? 'Quantidade' : ''}>
                  <Entrada inputMode="numeric" value={l.quantidade} onChange={(e) => mudar(i, 'quantidade', e.target.value)} />
                </Campo>
                <Campo rotulo={i === 0 ? 'Valor un. (R$)' : ''}>
                  <Entrada inputMode="decimal" value={l.valorUnitario} onChange={(e) => mudar(i, 'valorUnitario', e.target.value)} />
                </Campo>
                <button
                  type="button"
                  aria-label={`Remover linha ${i + 1}`}
                  disabled={linhas.length === 1}
                  onClick={() => setLinhas(linhas.filter((_, n) => n !== i))}
                  className="rounded-lg border border-borda px-2.5 py-2 text-sm text-slate-600 transition hover:bg-slate-50 hover:text-tinta disabled:cursor-not-allowed disabled:opacity-40 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-marca-600"
                >
                  Remover
                </button>
              </div>
            ))}
            <Botao variante="neutro" onClick={() => setLinhas([...linhas, { ...LINHA_VAZIA }])}>
              Adicionar tipo
            </Botao>
          </div>

          {escolhido && (
            <div className="rounded-lg border border-borda bg-fundo px-3.5 py-2.5 text-sm">
              <span className="num">
                Repartido {moeda(total)} de {moeda(escolhido.valor)}
              </span>
              {resta > 0 && <span className="num text-suave"> · resta {moeda(resta)}</span>}
              {passou && <span className="num font-medium text-red-700"> · passou {moeda(-resta)}</span>}
            </div>
          )}

          {salvar.isError && <ErroQuery erro={salvar.error} />}
          <Botao type="submit" disabled={salvar.isPending || !lancamentoId || total <= 0 || passou}>
            {salvar.isPending ? 'Salvando…' : 'Adicionar ao estoque'}
          </Botao>
        </form>
      )}
    </Card>
  )
}

function FormUso({ itens, aoSalvar }: { itens: EmbalagemItemLinha[]; aoSalvar: () => void }) {
  const qc = useQueryClient()
  const hoje = hojeISO()
  const [data, setData] = useState(hoje)
  const [obs, setObs] = useState('')
  const [qtds, setQtds] = useState<Record<number, string>>({})

  const salvar = useMutation({
    mutationFn: () =>
      api.post('/admin/financeiro/embalagem/usos', {
        data,
        observacao: obs || null,
        itens: itens
          .map((i) => ({ itemId: i.id, quantidade: Number(qtds[i.id] ?? '') || 0 }))
          .filter((i) => i.quantidade > 0),
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['embalagem-estoque'] })
      qc.invalidateQueries({ queryKey: ['embalagem-usos'] })
      qc.invalidateQueries({ queryKey: ['margem'] })
      aoSalvar()
    },
  })

  // Pedidos do dia escolhido: so pergunta quando a data esta completa (campo date vazio vem como '').
  const pedidos = useQuery({
    queryKey: ['embalagem-pedidos', data],
    queryFn: () => api.get<PedidoDoDia[]>('/admin/financeiro/embalagem/pedidos', { data }),
    enabled: data.length === 10,
  })

  const total = itens.reduce((s, i) => s + (Number(qtds[i.id] ?? '') || 0) * i.valorUnitario, 0)
  const algum = itens.some((i) => (Number(qtds[i.id] ?? '') || 0) > 0)
  const excede = itens.filter((i) => (Number(qtds[i.id] ?? '') || 0) > i.quantidade)

  return (
    <div className="grid gap-5 md:grid-cols-[minmax(0,1fr)_minmax(0,22rem)]">
      <PedidosDoDiaGrid data={data} consulta={pedidos} />

    <form
      className="space-y-4"
      onSubmit={(e) => {
        e.preventDefault()
        salvar.mutate()
      }}
    >
      <Campo rotulo="Dia do uso">
        <Entrada type="date" required max={hoje} value={data} onChange={(e) => setData(e.target.value)} />
      </Campo>

      <div className="space-y-1">
        <p className="text-xs font-medium text-suave">Quantidades</p>
        <ul className="divide-y divide-borda/70 rounded-lg border border-borda">
          {itens.map((i) => (
            <li key={i.id} className="flex items-center justify-between gap-3 px-3 py-2">
              <span className="min-w-0 text-sm">
                {i.nome}
                <span className="num block text-xs text-suave">
                  {numero(i.quantidade)} em estoque · {moeda(i.valorUnitario)} un.
                </span>
              </span>
              <Entrada
                inputMode="numeric"
                aria-label={`Quantidade de ${i.nome}`}
                className="w-24 text-right"
                value={qtds[i.id] ?? ''}
                onChange={(e) => setQtds({ ...qtds, [i.id]: e.target.value })}
              />
            </li>
          ))}
        </ul>
      </div>

      <Campo rotulo="Observação (opcional)">
        <Entrada value={obs} onChange={(e) => setObs(e.target.value)} placeholder="Ex.: dia de pico, reposição" />
      </Campo>

      {excede.length > 0 && (
        <Aviso tipo="erro">
          Sem saldo para {excede.map((i) => `${i.nome} (tem ${i.quantidade})`).join(', ')}.
        </Aviso>
      )}
      {salvar.isError && <ErroQuery erro={salvar.error} />}

      <div className="flex flex-wrap items-center gap-3">
        <Botao type="submit" disabled={salvar.isPending || !algum || excede.length > 0}>
          {salvar.isPending ? 'Salvando…' : 'Lançar uso'}
        </Botao>
        <span className="num text-sm text-suave">Custo do dia: {moeda(total)}</span>
      </div>
    </form>
    </div>
  )
}

/** Quem comprou e o que, no dia escolhido: ajuda a lembrar quantas caixas de cada tipo sairam. */
function PedidosDoDiaGrid({ data, consulta }: { data: string; consulta: ReturnType<typeof useQuery<PedidoDoDia[]>> }) {
  const lista = consulta.data ?? []
  return (
    <section aria-label="Pedidos do dia" className="min-w-0">
      <p className="mb-1 flex items-baseline justify-between gap-2 text-xs font-medium text-suave">
        <span>Pedidos de {data ? dataBR(data) : 'o dia escolhido'}</span>
        {consulta.data && <span className="num">{lista.length}</span>}
      </p>
      <div className="max-h-72 overflow-y-auto rounded-lg border border-borda md:max-h-[26rem]">
        {consulta.isPending && consulta.fetchStatus !== 'idle' && <Carregando />}
        {consulta.isError && <div className="p-3"><ErroQuery erro={consulta.error} /></div>}
        {!data && <Vazio>Escolha o dia do uso para ver os pedidos.</Vazio>}
        {consulta.data && lista.length === 0 && <Vazio>Nenhum pedido neste dia.</Vazio>}
        {lista.length > 0 && (
          <ul className="divide-y divide-borda/70">
            {lista.map((p) => (
              <li key={p.id} className="px-3 py-2 text-sm">
                <p className="flex items-baseline justify-between gap-2">
                  <span className="min-w-0 truncate font-medium">{p.cliente?.trim() || 'Sem nome'}</span>
                  <span className="shrink-0 text-xs text-suave">{p.canal}</span>
                </p>
                <ul className="mt-0.5 space-y-0.5 text-xs text-slate-600">
                  {p.itens.map((i, n) => (
                    <li key={n} className="flex gap-1.5">
                      <span className="num shrink-0 text-suave">{numero(i.quantidade)}×</span>
                      <span className="min-w-0 truncate" title={i.nome}>{i.nome}</span>
                    </li>
                  ))}
                  {p.itens.length === 0 && <li className="text-suave">Sem itens gravados</li>}
                </ul>
              </li>
            ))}
          </ul>
        )}
      </div>
    </section>
  )
}

function Usos() {
  const qc = useQueryClient()
  const lista = useQuery({ queryKey: ['embalagem-usos'], queryFn: () => api.get<UsoLinha[]>('/admin/financeiro/embalagem/usos') })
  const remover = useMutation({
    mutationFn: (id: number) => api.del(`/admin/financeiro/embalagem/usos/${id}`),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['embalagem-usos'] })
      qc.invalidateQueries({ queryKey: ['embalagem-estoque'] })
      qc.invalidateQueries({ queryKey: ['margem'] })
    },
  })

  return (
    <Card className="mt-5" titulo="Usos lançados">
      {lista.isPending && <Carregando />}
      {lista.isError && <ErroQuery erro={lista.error} />}
      {lista.data?.length === 0 && <Vazio>Nenhum uso lançado ainda.</Vazio>}
      {!!lista.data?.length && (
        <ul className="divide-y divide-borda/70">
          {lista.data.map((u) => (
            <li key={u.id} className="flex flex-wrap items-start justify-between gap-3 py-3">
              <div className="min-w-0">
                <p className="text-sm font-medium">
                  {dataBR(u.data)} · <span className="num">{moeda(u.total)}</span>
                </p>
                <p className="mt-0.5 text-xs text-suave">
                  {u.itens.map((i) => `${i.quantidade}× ${i.nome}`).join(' · ')}
                  {u.observacao && ` · ${u.observacao}`}
                </p>
              </div>
              <button
                type="button"
                onClick={() => remover.mutate(u.id)}
                title="Desfaz o lançamento e devolve as unidades ao estoque"
                className="rounded px-1 text-sm font-medium text-red-700 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-red-600"
              >
                Desfazer
              </button>
            </li>
          ))}
        </ul>
      )}
      {remover.isError && (
        <div className="mt-3">
          <ErroQuery erro={remover.error} />
        </div>
      )}
    </Card>
  )
}
