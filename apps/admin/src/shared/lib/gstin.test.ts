// The vectors of tests/Kalgee.UnitTests/Tax/GstinTests.cs (BE-T-058), so the form and the API agree.
import { describe, expect, it } from 'vitest'
import { gstinCheckCharacter, gstinError, panOfGstin } from './gstin'

describe('UI-T-017: the GSTIN rules (shared server vectors)', () => {
  it.each(['27AAPFU0939F1ZV', '24AAAAA0000A1Z8', '  27aapfu0939f1zv \n'])('UI-T-017: accepts %j', (text) => {
    expect(gstinError(text)).toBeNull()
  })

  it('UI-T-017: refuses the wrong check character of the acceptance example and computes the right one', () => {
    expect(gstinError('24AAAAA0000A1Z5')).toBe('check-character')
    expect(gstinCheckCharacter('24AAAAA0000A1Z')).toBe('8')
    expect(panOfGstin('24AAAAA0000A1Z8')).toBe('AAAAA0000A')
  })

  it.each(['', '24AAAAA0000A1Z', '24AAAAA0000A1Z88', '2XAAAAA0000A1Z8', '24AAAA00000A1Z8', '24AAAAA0000A0Z8', '24AAAAA0000A1X8', '24AAAAA0000A1Z-', '24AAAAA 000A1Z8'])(
    'UI-T-017: refuses the format of %j',
    (text) => {
      expect(gstinError(text)).toBe('format')
    },
  )

  it.each(['00', '39', '40', '96', '98'])('UI-T-017: refuses state code %s even with a right check character', (state) => {
    const first14 = `${state}AAAAA0000A1Z`
    expect(gstinError(first14 + gstinCheckCharacter(first14))).toBe('state-code')
  })

  it.each(['01', '38', '97', '99'])('UI-T-017: accepts state code %s', (state) => {
    const first14 = `${state}AAAAA0000A1Z`
    expect(gstinError(first14 + gstinCheckCharacter(first14))).toBeNull()
  })
})
