# DUO NUTRI — Protótipo do site

Protótipo visual do novo site da DUO NUTRI (suplementos: whey, creatina, pré-treino, vitaminas).
HTML, CSS e JavaScript puros, sem dependências nem build.

## Como rodar

A abertura em 3D usa WebGL e carrega o logo como textura, então o site precisa ser servido por HTTP
(abrir o `index.html` direto do disco, via `file://`, bloqueia a textura):

```bash
python3 -m http.server 8000
# depois abra http://localhost:8000
```

Ou publique a pasta como está no GitHub Pages, Netlify ou Vercel.

## Estrutura

```
index.html   → marcação da página (abertura 3D + home)
styles.css   → estilos, animações e regras para celular (≤ 820px)
script.js    → abertura 3D (WebGL), filtros de produtos, sacola e newsletter
assets/      → logo e fotos
```

## O que tem

- **Abertura 3D**: pote prateado com "DUO NUTRI", começa de frente e gira nos eixos X e Y sobre fundo em degradê.
  Some sozinha após ~9 s ou no botão "Entrar no site"; o botão "↺ Rever abertura" no rodapé mostra de novo.
  Renderizado em WebGL puro (função `startGL` em `script.js`): cilindro, tampa frisada e material metálico.
- **Home**: hero com vidro desfocado sobre a foto, categorias, mais vendidos com filtro, seção da marca,
  rituais, banner de kits, vantagens, newsletter e rodapé.
- **Responsivo**: layout próprio para celular via media query em `styles.css`.

## Pendências antes de publicar

- Textos entre `[colchetes]` (preços, marcas, frete, parcelamento, CNPJ, texto institucional) são placeholders.
- As fotos em `assets/` (exceto o logo) são **imagens de referência provisórias**; algumas vêm de campanhas
  de outras marcas. Trocar por fotos próprias ou licenciadas.
- Imagens dos produtos são potes desenhados em CSS; trocar por fotos reais dos produtos.
- Sacola, busca, conta e newsletter são apenas visuais (sem back-end).
