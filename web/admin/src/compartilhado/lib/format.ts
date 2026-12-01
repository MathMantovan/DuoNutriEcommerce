const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })
const num = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 3 })
const pct = new Intl.NumberFormat('pt-BR', { style: 'percent', minimumFractionDigits: 1, maximumFractionDigits: 1 })

export const moeda = (v: number | null | undefined) => (v == null ? '–' : brl.format(v))
export const numero = (v: number | null | undefined) => (v == null ? '–' : num.format(v))
export const percentual = (v: number | null | undefined) => (v == null ? '–' : pct.format(v))

/** 'yyyy-MM-dd' -> dd/MM/yyyy sem passar por Date (evita deslocar de dia por fuso). */
export const dataBR = (iso: string | null | undefined) => {
  if (!iso) return '–'
  const [a, m, d] = iso.slice(0, 10).split('-')
  return `${d}/${m}/${a}`
}

export const dataHoraBR = (iso: string | null | undefined) =>
  iso
    ? new Intl.DateTimeFormat('pt-BR', {
        dateStyle: 'short',
        timeStyle: 'short',
        timeZone: 'America/Sao_Paulo',
      }).format(new Date(iso))
    : '–'

export const paraISO = (d: Date) => {
  const p = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`
}

/** Hoje no fuso de Sao Paulo, como yyyy-MM-dd. */
export const hojeISO = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Sao_Paulo' }).format(new Date())

export const somarDias = (iso: string, dias: number) => {
  const [a, m, d] = iso.split('-').map(Number)
  return paraISO(new Date(a, m - 1, d + dias))
}

/** Variação percentual vs período anterior; null quando não há base de comparação. */
export const variacao = (atual: number, anterior: number) => (anterior === 0 ? null : (atual - anterior) / anterior)

/** Uma cor fixa por canal, usada em todos os gráficos. */
export const CORES_CANAL: Record<string, string> = {
  'Mercado Livre': '#d99a00',
  Amazon: '#2b3a4f',
  Shopee: '#ee4d2d',
  TikTok: '#0f9d9a',
  'Venda Direta/WhatsApp': '#7c3aed',
}
export const corCanal = (nome: string) => CORES_CANAL[nome] ?? '#8a94a3'
