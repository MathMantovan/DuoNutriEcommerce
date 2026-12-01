import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState, type FormEvent } from 'react'
import { Aviso, Badge, Botao, Campo, Card, Carregando, cx, Entrada, ErroQuery, Modal, Selecao, Titulo, Vazio } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { moeda } from '@/compartilhado/lib/format'
import type { ProdutoAdmin, ProdutoInventario, SkuAdmin } from '../tipos'

const CATEGORIAS = ['proteina', 'creatina', 'pre', 'vitamina', 'kit']
const BADGE = { Ok: 'verde', Pendente: 'amarelo', Erro: 'vermelho' } as const
const num = (s: string) => Number(s.replace(',', '.'))

export default function Catalogo() {
  const qc = useQueryClient()
  const lista = useQuery({ queryKey: ['catalogo'], queryFn: () => api.get<ProdutoAdmin[]>('/admin/loja/produtos') })
  const [editando, setEditando] = useState<number | 'novo' | null>(null)
  const atual = lista.data?.find((p) => p.id === editando) ?? null

  return (
    <>
      <Titulo sub="Vitrine da loja. SKU, estoque e NF-e continuam no Bling." acao={<Botao onClick={() => setEditando('novo')}>Novo produto</Botao>}>Catálogo</Titulo>
      {lista.isPending && <Carregando />}
      {lista.isError && <ErroQuery erro={lista.error} />}
      {lista.data?.length === 0 && <Vazio>Nenhum produto cadastrado.</Vazio>}
      <div className="grid gap-3">
        {lista.data?.map((p) => (
          <Card key={p.id}>
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div>
                <div className="font-medium">{p.nome} <Badge cor={p.publicado ? 'verde' : 'cinza'}>{p.publicado ? 'Publicado' : 'Rascunho'}</Badge></div>
                <div className="text-sm text-suave">{p.categoria} · /{p.slug} · {p.skus.length} SKU(s)</div>
              </div>
              <Botao variante="neutro" onClick={() => setEditando(p.id)}>Editar</Botao>
            </div>
          </Card>
        ))}
      </div>
      <Modal aberto={editando !== null} titulo={editando === 'novo' ? 'Novo produto' : (atual?.nome ?? 'Produto')} onFechar={() => setEditando(null)}>
        {editando !== null && (
          <Editor key={String(editando)} produto={atual} aoSalvar={(id) => { qc.invalidateQueries({ queryKey: ['catalogo'] }); setEditando(id) }} />
        )}
      </Modal>
    </>
  )
}

function Editor({ produto, aoSalvar }: { produto: ProdutoAdmin | null; aoSalvar: (id: number) => void }) {
  const [f, setF] = useState({
    nome: produto?.nome ?? '', slug: produto?.slug ?? '', descricao: produto?.descricao ?? '', marca: produto?.marca ?? 'DUO NUTRI',
    categoria: produto?.categoria ?? 'proteina', seoTitulo: produto?.seoTitulo ?? '', seoDescricao: produto?.seoDescricao ?? '', publicado: produto?.publicado ?? false,
  })
  const set = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value })
  const salvar = useMutation({
    mutationFn: () => {
      const corpo = { ...f, slug: f.slug || null, seoTitulo: f.seoTitulo || null, seoDescricao: f.seoDescricao || null }
      return produto ? api.put<ProdutoAdmin>(`/admin/loja/produtos/${produto.id}`, corpo) : api.post<ProdutoAdmin>('/admin/loja/produtos', corpo)
    },
    onSuccess: (p) => aoSalvar(p.id),
  })
  const enviar = (e: FormEvent) => { e.preventDefault(); salvar.mutate() }

  return (
    <div className="space-y-5">
      <form onSubmit={enviar} className="space-y-3">
        <Campo rotulo="Nome"><Entrada value={f.nome} onChange={set('nome')} required /></Campo>
        <div className="grid grid-cols-2 gap-3">
          <Campo rotulo="Categoria"><Selecao value={f.categoria} onChange={set('categoria')}>{CATEGORIAS.map((c) => <option key={c}>{c}</option>)}</Selecao></Campo>
          <Campo rotulo="Marca"><Entrada value={f.marca} onChange={set('marca')} /></Campo>
        </div>
        <Campo rotulo="Slug (URL)" dica="Vazio = gerado do nome."><Entrada value={f.slug} onChange={set('slug')} /></Campo>
        <Campo rotulo="Descrição"><textarea className="w-full rounded-lg border border-borda p-2 text-sm" rows={4} value={f.descricao} onChange={set('descricao')} /></Campo>
        <Campo rotulo="Título SEO"><Entrada value={f.seoTitulo} onChange={set('seoTitulo')} /></Campo>
        <Campo rotulo="Descrição SEO"><Entrada value={f.seoDescricao} onChange={set('seoDescricao')} /></Campo>
        <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={f.publicado} onChange={(e) => setF({ ...f, publicado: e.target.checked })} /> Publicado na loja</label>
        {salvar.isError && <ErroQuery erro={salvar.error} />}
        <Botao type="submit" disabled={salvar.isPending}>{produto ? 'Salvar' : 'Criar produto'}</Botao>
      </form>
      {produto && <><Skus produto={produto} /><Imagens produto={produto} /></>}
    </div>
  )
}

function Skus({ produto }: { produto: ProdutoAdmin }) {
  const qc = useQueryClient()
  const refresh = () => qc.invalidateQueries({ queryKey: ['catalogo'] })
  // O caminho normal é publicar o que o Bling já conhece; cadastrar do zero é a saída para item inédito.
  const [modo, setModo] = useState<'inventario' | 'novo'>('inventario')
  const reenviar = useMutation({ mutationFn: (id: number) => api.post(`/admin/loja/skus/${id}/reenviar`), onSuccess: refresh })
  const atualizar = useMutation({
    mutationFn: (s: SkuAdmin) => api.put(`/admin/loja/skus/${s.id}`, { rotulo: s.rotulo, preco: s.preco, precoDe: s.precoDe, estoqueSeguranca: s.estoqueSeguranca, ordem: s.ordem, ativo: s.ativo }),
    onSuccess: refresh,
  })

  return (
    <section>
      <h4 className="mb-2 font-semibold">Variantes</h4>
      {produto.skus.length === 0 && <p className="mb-2 text-sm text-suave">Nenhuma variante ainda. Escolha um item do inventário abaixo.</p>}
      {produto.skus.map((k) => (
        <div key={k.id} className="mb-2 rounded-lg border border-borda p-3 text-sm">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span>
              <strong>{k.codigo}</strong> · {k.rotulo} · <span className="num">{moeda(k.preco)}</span> · <span className="num">saldo Bling {k.saldo}</span> (seg. {k.estoqueSeguranca})
            </span>
            <span className="flex items-center gap-2">
              <Badge cor={BADGE[k.statusBling]} title={k.blingErro ?? ''}>Bling: {k.statusBling}</Badge>
              {k.statusBling !== 'Ok' && <Botao variante="neutro" onClick={() => reenviar.mutate(k.produtoId)}>Reenviar</Botao>}
              <Botao variante="neutro" onClick={() => atualizar.mutate({ ...k, ativo: !k.ativo })}>{k.ativo ? 'Desativar' : 'Ativar'}</Botao>
            </span>
          </div>
          {k.blingErro && <div className="mt-1 text-xs text-suave">{k.blingErro}</div>}
        </div>
      ))}

      <div className="mt-4 rounded-lg border border-borda p-3">
        <div className="mb-3 inline-flex rounded-lg border border-borda p-0.5">
          {([['inventario', 'Do inventário'], ['novo', 'Cadastrar novo']] as const).map(([id, rotulo]) => (
            <button
              key={id}
              type="button"
              aria-pressed={modo === id}
              onClick={() => setModo(id)}
              className={cx(
                'rounded-md px-3 py-1.5 text-sm font-medium transition focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-marca-600',
                modo === id ? 'bg-marca-50 text-marca-700' : 'text-slate-600 hover:text-tinta',
              )}
            >
              {rotulo}
            </button>
          ))}
        </div>
        {modo === 'inventario'
          ? <DoInventario produto={produto} aoVincular={refresh} />
          : <CadastrarNovo produto={produto} aoCriar={refresh} />}
      </div>
    </section>
  )
}

/** Escolhe um item que já existe no inventário e define só a apresentação dele na loja. */
function DoInventario({ produto, aoVincular }: { produto: ProdutoAdmin; aoVincular: () => void }) {
  const qc = useQueryClient()
  const [busca, setBusca] = useState('')
  const [termo, setTermo] = useState('')
  const [escolhido, setEscolhido] = useState<ProdutoInventario | null>(null)
  const [f, setF] = useState({ rotulo: '', preco: '', precoDe: '', seguranca: '0' })

  useEffect(() => {
    const t = setTimeout(() => setTermo(busca), 250)
    return () => clearTimeout(t)
  }, [busca])

  const inventario = useQuery({
    queryKey: ['inventario-vitrine', termo],
    queryFn: () => api.get<ProdutoInventario[]>('/admin/loja/inventario', { q: termo }),
    enabled: !escolhido,
  })

  const vincular = useMutation({
    mutationFn: () => api.post(`/admin/loja/produtos/${produto.id}/skus/vincular`, {
      produtoId: escolhido!.produtoId,
      rotulo: f.rotulo,
      preco: num(f.preco),
      precoDe: f.precoDe ? num(f.precoDe) : null,
      estoqueSeguranca: Number(f.seguranca) || 0,
      ordem: produto.skus.length,
    }),
    onSuccess: () => {
      setEscolhido(null)
      setF({ rotulo: '', preco: '', precoDe: '', seguranca: '0' })
      qc.invalidateQueries({ queryKey: ['inventario-vitrine'] })
      aoVincular()
    },
  })

  const s = (k: keyof typeof f) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value })

  if (escolhido) {
    return (
      <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); vincular.mutate() }}>
        <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-marca-50 px-3 py-2 text-sm">
          <span>
            <strong>{escolhido.sku}</strong> · {escolhido.nome} · <span className="num">saldo {escolhido.saldo}</span>
          </span>
          <button
            type="button"
            onClick={() => setEscolhido(null)}
            className="rounded font-medium text-marca-700 underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-marca-600"
          >
            Trocar
          </button>
        </div>
        <div className="grid grid-cols-2 gap-2">
          <Campo rotulo="Variante" dica="Vazio usa o nome do produto"><Entrada value={f.rotulo} onChange={s('rotulo')} placeholder={escolhido.nome} /></Campo>
          <Campo rotulo="Preço"><Entrada inputMode="decimal" value={f.preco} onChange={s('preco')} required /></Campo>
          <Campo rotulo="Preço “de” (opcional)"><Entrada inputMode="decimal" value={f.precoDe} onChange={s('precoDe')} /></Campo>
          <Campo rotulo="Estoque de segurança" dica="Reservado, não aparece na loja"><Entrada inputMode="numeric" value={f.seguranca} onChange={s('seguranca')} /></Campo>
        </div>
        {vincular.isError && <ErroQuery erro={vincular.error} />}
        <Botao type="submit" disabled={vincular.isPending}>{vincular.isPending ? 'Adicionando…' : 'Adicionar à vitrine'}</Botao>
      </form>
    )
  }

  return (
    <div className="space-y-2">
      <Entrada value={busca} onChange={(e) => setBusca(e.target.value)} placeholder="Buscar no inventário por SKU ou nome…" aria-label="Buscar no inventário" />
      {inventario.isPending && <Carregando texto="Buscando…" />}
      {inventario.isError && <ErroQuery erro={inventario.error} />}
      {inventario.data?.length === 0 && <Vazio>Nada encontrado no inventário. O que vem do Bling aparece aqui depois da sincronização.</Vazio>}
      {!!inventario.data?.length && (
        <ul className="max-h-64 divide-y divide-borda/70 overflow-y-auto rounded-lg border border-borda">
          {inventario.data.map((p) => (
            <li key={p.produtoId}>
              <button
                type="button"
                disabled={p.jaNaVitrine}
                onClick={() => { setEscolhido(p); setF({ rotulo: '', preco: '', precoDe: '', seguranca: '0' }) }}
                className="flex w-full items-center justify-between gap-3 px-3 py-2 text-left text-sm transition hover:bg-slate-50 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-marca-600 disabled:cursor-not-allowed disabled:bg-slate-50/60 disabled:hover:bg-slate-50/60"
              >
                <span className="min-w-0">
                  <span className="font-medium">{p.sku}</span> <span className={p.jaNaVitrine ? 'text-suave' : ''}>· {p.nome}</span>
                  {p.jaNaVitrine && <span className="mt-0.5 block text-xs text-suave">já na vitrine em “{p.vitrineNome}”</span>}
                </span>
                <span className="num shrink-0 text-xs text-slate-600">saldo {p.saldo}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
      <p className="text-xs text-suave">Código, custo, EAN e dimensões vêm do Bling — aqui se define só como o item aparece na loja.</p>
    </div>
  )
}

/** Saída para produto que ainda não existe no Bling: cadastra aqui e envia para lá. */
function CadastrarNovo({ produto, aoCriar }: { produto: ProdutoAdmin; aoCriar: () => void }) {
  const vazio = { codigo: '', rotulo: '', preco: '', precoDe: '', seguranca: '0', ean: '', peso: '', custo: '' }
  const [n, setN] = useState(vazio)
  const criar = useMutation({
    mutationFn: () => api.post(`/admin/loja/produtos/${produto.id}/skus`, {
      codigo: n.codigo, rotulo: n.rotulo, preco: num(n.preco), precoDe: n.precoDe ? num(n.precoDe) : null, estoqueSeguranca: Number(n.seguranca) || 0,
      ordem: produto.skus.length, ean: n.ean || null, pesoGramas: n.peso ? Number(n.peso) : null, alturaCm: null, larguraCm: null, comprimentoCm: null,
      precoCusto: n.custo ? num(n.custo) : null,
    }),
    onSuccess: () => { setN(vazio); aoCriar() },
  })
  const s = (k: keyof typeof n) => (e: { target: { value: string } }) => setN({ ...n, [k]: e.target.value })

  return (
    <form className="grid grid-cols-2 gap-2" onSubmit={(e) => { e.preventDefault(); criar.mutate() }}>
      <Campo rotulo="Código do SKU"><Entrada value={n.codigo} onChange={s('codigo')} required /></Campo>
      <Campo rotulo="Variante (ex.: Chocolate 900 g)"><Entrada value={n.rotulo} onChange={s('rotulo')} required /></Campo>
      <Campo rotulo="Preço"><Entrada inputMode="decimal" value={n.preco} onChange={s('preco')} required /></Campo>
      <Campo rotulo="Preço “de” (opcional)"><Entrada inputMode="decimal" value={n.precoDe} onChange={s('precoDe')} /></Campo>
      <Campo rotulo="Estoque de segurança"><Entrada inputMode="numeric" value={n.seguranca} onChange={s('seguranca')} /></Campo>
      <Campo rotulo="Custo (opcional)"><Entrada inputMode="decimal" value={n.custo} onChange={s('custo')} /></Campo>
      <Campo rotulo="EAN/GTIN"><Entrada value={n.ean} onChange={s('ean')} /></Campo>
      <Campo rotulo="Peso (g)"><Entrada inputMode="numeric" value={n.peso} onChange={s('peso')} /></Campo>
      <div className="col-span-2">
        {criar.isError && <ErroQuery erro={criar.error} />}
        <Aviso tipo="alerta">Use só para produto que ainda não existe no Bling: o SKU é criado aqui e enviado para lá (se BLING_READ_ONLY=false).</Aviso>
        <Botao type="submit" className="mt-2" disabled={criar.isPending}>Criar SKU no Bling</Botao>
      </div>
    </form>
  )
}

function Imagens({ produto }: { produto: ProdutoAdmin }) {
  const qc = useQueryClient()
  const refresh = () => qc.invalidateQueries({ queryKey: ['catalogo'] })
  const [url, setUrl] = useState('')
  const add = useMutation({
    mutationFn: (u: string) => api.post(`/admin/loja/produtos/${produto.id}/imagens`, { url: u, alt: produto.nome, ordem: produto.imagens.length }),
    onSuccess: () => { setUrl(''); refresh() },
  })
  const remover = useMutation({ mutationFn: (id: number) => api.del(`/admin/loja/imagens/${id}`), onSuccess: refresh })
  const upload = useMutation({
    mutationFn: async (file: File) => {
      const fd = new FormData(); fd.append('arquivo', file)
      const r = await api.upload<{ url: string }>('/admin/loja/upload', fd)
      return add.mutateAsync(r.url)
    },
  })
  return (
    <section>
      <h4 className="mb-2 font-semibold">Imagens</h4>
      <div className="mb-2 flex flex-wrap gap-2">
        {produto.imagens.map((i) => (
          <div key={i.id} className="relative"><img src={i.url.startsWith('/media') ? `/api${i.url}` : i.url} alt={i.alt} className="h-20 w-20 rounded object-cover" />
            <button type="button" onClick={() => remover.mutate(i.id)} className="absolute right-0 top-0 rounded bg-white/90 px-1 text-xs">✕</button></div>
        ))}
      </div>
      <input type="file" accept="image/jpeg,image/png,image/webp" onChange={(e) => e.target.files?.[0] && upload.mutate(e.target.files[0])} />
      <div className="mt-2 flex gap-2"><Entrada placeholder="ou cole uma URL de imagem" value={url} onChange={(e) => setUrl(e.target.value)} /><Botao variante="neutro" onClick={() => url && add.mutate(url)}>Adicionar</Botao></div>
      {(upload.isError || add.isError) && <ErroQuery erro={upload.error ?? add.error} />}
    </section>
  )
}
