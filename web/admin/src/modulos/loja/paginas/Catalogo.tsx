import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type FormEvent } from 'react'
import { Aviso, Badge, Botao, Campo, Card, Carregando, Entrada, ErroQuery, Modal, Selecao, Titulo, Vazio } from '@/compartilhado/componentes/ui'
import { api } from '@/compartilhado/lib/api'
import { moeda } from '@/compartilhado/lib/format'
import type { ProdutoAdmin, SkuAdmin } from '@/modulos/loja/tipos'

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
  const vazio = { codigo: '', rotulo: '', preco: '', precoDe: '', seguranca: '0', ean: '', peso: '', custo: '' }
  const [n, setN] = useState(vazio)
  const criar = useMutation({
    mutationFn: () => api.post(`/admin/loja/produtos/${produto.id}/skus`, {
      codigo: n.codigo, rotulo: n.rotulo, preco: num(n.preco), precoDe: n.precoDe ? num(n.precoDe) : null, estoqueSeguranca: Number(n.seguranca) || 0,
      ordem: produto.skus.length, ean: n.ean || null, pesoGramas: n.peso ? Number(n.peso) : null, alturaCm: null, larguraCm: null, comprimentoCm: null,
      precoCusto: n.custo ? num(n.custo) : null,
    }),
    onSuccess: () => { setN(vazio); refresh() },
  })
  const reenviar = useMutation({ mutationFn: (id: number) => api.post(`/admin/loja/skus/${id}/reenviar`), onSuccess: refresh })
  const atualizar = useMutation({
    mutationFn: (s: SkuAdmin) => api.put(`/admin/loja/skus/${s.id}`, { rotulo: s.rotulo, preco: s.preco, precoDe: s.precoDe, estoqueSeguranca: s.estoqueSeguranca, ordem: s.ordem, ativo: s.ativo }),
    onSuccess: refresh,
  })
  const s = (k: keyof typeof n) => (e: { target: { value: string } }) => setN({ ...n, [k]: e.target.value })

  return (
    <section>
      <h4 className="mb-2 font-semibold">SKUs</h4>
      {produto.skus.map((k) => (
        <div key={k.id} className="mb-2 rounded-lg border border-borda p-3 text-sm">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <span><strong>{k.codigo}</strong> · {k.rotulo} · {moeda(k.preco)} · saldo Bling {k.saldo} (seg. {k.estoqueSeguranca})</span>
            <span className="flex items-center gap-2">
              <Badge cor={BADGE[k.statusBling]} title={k.blingErro ?? ''}>Bling: {k.statusBling}</Badge>
              {k.statusBling !== 'Ok' && <Botao variante="neutro" onClick={() => reenviar.mutate(k.produtoId)}>Reenviar</Botao>}
              <Botao variante="neutro" onClick={() => atualizar.mutate({ ...k, ativo: !k.ativo })}>{k.ativo ? 'Desativar' : 'Ativar'}</Botao>
            </span>
          </div>
          {k.blingErro && <div className="mt-1 text-xs text-suave">{k.blingErro}</div>}
        </div>
      ))}
      <form className="mt-3 grid grid-cols-2 gap-2" onSubmit={(e) => { e.preventDefault(); criar.mutate() }}>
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
          <Aviso tipo="info">O SKU é criado aqui e enviado ao Bling (se BLING_READ_ONLY=false).</Aviso>
          <Botao type="submit" className="mt-2" disabled={criar.isPending}>Adicionar SKU</Botao>
        </div>
      </form>
    </section>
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
