import { Link } from 'react-router-dom'
import { moeda, urlImagem, type ProdutoResumo } from '../lib/api'

export function Pote({ nome }: { nome: string }) {
  return (
    <div className="pote" aria-hidden="true"><img src="/assets/logo-dark.png" alt="" /><span className="mono">{nome}</span></div>
  )
}

export function Cartao({ p }: { p: ProdutoResumo }) {
  const img = urlImagem(p.imagem)
  return (
    <Link to={`/produto/${p.slug}`} className="pcard">
      <div className="pbox">{img ? <img src={img} alt={p.nome} loading="lazy" /> : <Pote nome={p.nome} />}</div>
      <div className="mono pmarca">{p.marca}</div>
      <div className="pnome">{p.nome}</div>
      <div className="pfoot">
        <span>{p.precoDeMinimo && <s>{moeda(p.precoDeMinimo)}</s>} <b>{moeda(p.precoMinimo)}</b></span>
        {!p.disponivel && <span className="tag">Esgotado</span>}
      </div>
    </Link>
  )
}
