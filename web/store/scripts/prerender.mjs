// Pos-build: gera paginas de produto/categoria com <title>, meta, Open Graph e JSON-LD (SEO), sitemap e robots.
// Le o catalogo publicado da API (API_URL, padrao http://localhost:8080). Sem API, apenas avisa e segue.
import { mkdir, readFile, writeFile } from 'node:fs/promises'
import { join } from 'node:path'

const API = process.env.API_URL ?? 'http://localhost:8080'
const SITE = (process.env.SITE_URL ?? 'http://localhost:5174').replace(/\/$/, '')
const dist = new URL('../dist/', import.meta.url).pathname
const out = process.env.PRERENDER_OUT ?? dist      // em producao: volume servido pelo Caddy antes do build estatico
const esc = (s) => String(s ?? '').replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;')

async function get(p) {
  const r = await fetch(`${API}${p}`, { signal: AbortSignal.timeout(8000) })
  if (!r.ok) throw new Error(`${p} -> HTTP ${r.status}`)
  return r.json()
}

function pagina(shell, { titulo, descricao, url, imagem, jsonld, corpo }) {
  let h = shell.replace(/<title>.*?<\/title>/s, `<title>${esc(titulo)}</title>`)
  h = h.replace(/<meta name="description"[^>]*>/, `<meta name="description" content="${esc(descricao)}" />`)
  const og = `<link rel="canonical" href="${esc(url)}" />
<meta property="og:title" content="${esc(titulo)}" /><meta property="og:description" content="${esc(descricao)}" /><meta property="og:url" content="${esc(url)}" />${imagem ? `<meta property="og:image" content="${esc(imagem)}" />` : ''}<meta property="og:type" content="website" />${jsonld ? `<script type="application/ld+json">${JSON.stringify(jsonld).replace(/</g, '\\u003c')}</script>` : ''}`
  h = h.replace('</head>', `${og}\n</head>`)
  return h.replace('<div id="root"></div>', `<div id="root">${corpo}</div>`)
}

try {
  const shell = await readFile(join(dist, 'index.html'), 'utf8')
  const lista = await get('/store/produtos')
  const urls = [`${SITE}/`]
  for (const r of lista) {
    const p = await get(`/store/produtos/${encodeURIComponent(r.slug)}`)
    const url = `${SITE}/produto/${p.slug}`
    const img = p.imagens[0]?.url
    const imagemAbs = img ? (img.startsWith('http') ? img : `${SITE}/api${img}`) : null
    const preco = Math.min(...p.variantes.map((v) => v.preco))
    const html = pagina(shell, {
      titulo: p.seoTitulo || `${p.nome} — DUO NUTRI`, descricao: p.seoDescricao || (p.descricao || p.nome).slice(0, 155), url, imagem: imagemAbs,
      jsonld: { '@context': 'https://schema.org', '@type': 'Product', name: p.nome, description: p.descricao, brand: { '@type': 'Brand', name: p.marca }, image: imagemAbs ?? undefined,
        offers: { '@type': 'AggregateOffer', priceCurrency: 'BRL', lowPrice: preco, offerCount: p.variantes.length, availability: p.variantes.some((v) => v.disponivel > 0) ? 'https://schema.org/InStock' : 'https://schema.org/OutOfStock' } },
      corpo: `<h1>${esc(p.nome)}</h1><p>${esc(p.descricao)}</p>`,
    })
    await mkdir(join(out, 'produto', p.slug), { recursive: true })
    await writeFile(join(out, 'produto', p.slug, 'index.html'), html)
    urls.push(url)
  }
  await mkdir(out, { recursive: true })
  await writeFile(join(out, 'sitemap.xml'), `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n${urls.map((u) => `<url><loc>${esc(u)}</loc></url>`).join('\n')}\n</urlset>\n`)
  await writeFile(join(out, 'robots.txt'), `User-agent: *\nAllow: /\nDisallow: /carrinho\nDisallow: /checkout\nSitemap: ${SITE}/sitemap.xml\n`)
  console.log(`prerender: ${lista.length} produtos, sitemap e robots gerados.`)
} catch (e) {
  console.warn(`prerender ignorado (${e.message}). A loja funciona como SPA; rode novamente com a API no ar para gerar o SEO.`)
}
