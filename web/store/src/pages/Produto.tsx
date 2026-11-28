import { useEffect, useState } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { Pote } from '../components/Cartao'
import { Seo } from '../components/Seo'
import { api, ApiError, moeda, urlImagem } from '../lib/api'
import { useCarrinho } from '../lib/cart'
import { useFetch } from '../lib/useFetch'

export default function PaginaProduto() {
  const { slug = '' } = useParams()
  const nav = useNavigate()
  const { add } = useCarrinho()
  const { dados: p, erro, carregando } = useFetch(() => api.produto(slug), [slug])
  const [sel, setSel] = useState<number | null>(null)
  const [qtd, setQtd] = useState(1)
  const [img, setImg] = useState(0)
  useEffect(() => { setSel(null); setQtd(1); setImg(0) }, [slug])

  if (carregando) return <div className="wrap sec"><p>Carregando…</p></div>
  if (erro || !p) return <div className="wrap sec"><h1>{erro instanceof ApiError && erro.status === 404 ? 'Produto não encontrado' : 'Erro ao carregar o produto'}</h1></div>

  const v = p.variantes.find((x) => x.skuId === sel) ?? p.variantes.find((x) => x.disponivel > 0) ?? p.variantes[0]
  const imagens = p.imagens.map((i) => ({ ...i, url: urlImagem(i.url)! }))
  const comprar = () => {
    if (!v || v.disponivel <= 0) return
    add({ skuId: v.skuId, codigo: v.codigo, slug: p.slug, nome: p.nome, rotulo: v.rotulo, preco: v.preco, imagem: imagens[0]?.url ?? null, max: v.disponivel }, qtd)
    nav('/carrinho')
  }

  return (
    <div className="wrap sec produto">
      <Seo titulo={p.seoTitulo || `${p.nome} — DUO NUTRI`} descricao={p.seoDescricao || p.descricao.slice(0, 155)} />
      <div className="galeria">
        <div className="pbox grande">{imagens[img] ? <img src={imagens[img].url} alt={imagens[img].alt || p.nome} /> : <Pote nome={p.nome} />}</div>
        {imagens.length > 1 && <div className="thumbs">{imagens.map((i, k) => <button key={i.url} onClick={() => setImg(k)} aria-label={`Imagem ${k + 1}`}><img src={i.url} alt="" /></button>)}</div>}
      </div>
      <div>
        <div className="mono">{p.marca}</div>
        <h1>{p.nome}</h1>
        {v && <div className="preco">{v.precoDe && <s>{moeda(v.precoDe)}</s>} <b>{moeda(v.preco)}</b></div>}
        {p.variantes.length > 1 && (
          <div className="variantes" role="radiogroup" aria-label="Variante">
            {p.variantes.map((x) => (
              <button key={x.skuId} role="radio" aria-checked={x.skuId === v?.skuId} className={`filtro${x.skuId === v?.skuId ? ' ativo' : ''}`} disabled={x.disponivel <= 0}
                onClick={() => { setSel(x.skuId); setQtd(1) }}>{x.rotulo}{x.disponivel <= 0 ? ' (esgotado)' : ''}</button>
            ))}
          </div>
        )}
        {p.variantes.length === 1 && v && <p>{v.rotulo}</p>}
        {v && v.disponivel > 0 ? (
          <div className="comprar">
            <label>Qtd <input type="number" min={1} max={v.disponivel} value={qtd} onChange={(e) => setQtd(Math.max(1, Math.min(v.disponivel, Number(e.target.value) || 1)))} /></label>
            <button className="btn" onClick={comprar}>Adicionar à sacola</button>
            {v.disponivel <= 5 && <span className="tag">Restam {v.disponivel}</span>}
          </div>
        ) : <p className="tag">Produto esgotado</p>}
        {p.descricao && <p className="desc">{p.descricao}</p>}
      </div>
    </div>
  )
}
