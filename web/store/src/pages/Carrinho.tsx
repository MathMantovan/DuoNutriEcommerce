import { Link } from 'react-router-dom'
import { Seo } from '../components/Seo'
import { moeda, urlImagem } from '../lib/api'
import { subtotal, useCarrinho } from '../lib/cart'

export default function Carrinho() {
  const { itens, setQtd, remover } = useCarrinho()
  return (
    <div className="wrap sec">
      <Seo titulo="Sacola — DUO NUTRI" />
      <h1>Sacola</h1>
      {itens.length === 0 ? (
        <p>Sua sacola está vazia. <Link to="/">Continuar comprando</Link></p>
      ) : (
        <>
          <ul className="itens">
            {itens.map((i) => (
              <li key={i.skuId}>
                {i.imagem ? <img src={urlImagem(i.imagem)!} alt="" /> : <span className="thumb-vazio" />}
                <div className="info"><Link to={`/produto/${i.slug}`}>{i.nome}</Link><small>{i.rotulo} · {i.codigo}</small></div>
                <input type="number" min={1} max={Math.max(i.max, 1)} value={i.qtd} aria-label={`Quantidade de ${i.nome}`} onChange={(e) => setQtd(i.skuId, Number(e.target.value) || 1)} />
                <b>{moeda(i.preco * i.qtd)}</b>
                <button className="link" onClick={() => remover(i.skuId)} aria-label={`Remover ${i.nome}`}>Remover</button>
              </li>
            ))}
          </ul>
          <div className="resumo"><span>Subtotal</span><b>{moeda(subtotal(itens))}</b></div>
          <p className="mono">Frete calculado no checkout.</p>
          <Link to="/checkout" className="btn">Finalizar compra</Link>
        </>
      )}
    </div>
  )
}
