import { describe, expect, it } from 'vitest'
import { cpfValido, soDigitos } from './checkout'

describe('checkout', () => {
  it('valida CPF pelo digito verificador', () => {
    expect(cpfValido('529.982.247-25')).toBe(true)
    expect(cpfValido('52998224725')).toBe(true)
    expect(cpfValido('529.982.247-24')).toBe(false)
    expect(cpfValido('111.111.111-11')).toBe(false)
    expect(cpfValido('')).toBe(false)
  })
  it('remove nao-digitos', () => expect(soDigitos('01310-100')).toBe('01310100'))
})
