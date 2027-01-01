// Codes and names as the browser knows them.

export type ReferenceKind = 'countries' | 'currencies' | 'languages' | 'time-zones'

export interface ReferenceEntry {
  code: string
  name: string
}

const letters = Array.from({ length: 26 }, (_, i) => String.fromCharCode(97 + i))
const pairs = letters.flatMap((a) => letters.map((b) => a + b))

// codes that stand for no country, or for an old one under another name
const noCountries = new Set(['EU', 'EZ', 'UN', 'QO', 'ZZ', 'XA', 'XB'])

function name(type: 'region' | 'currency' | 'language', codes: string[]): ReferenceEntry[] {
  const names = new Intl.DisplayNames('en', { type, fallback: 'none' })
  return codes.flatMap((code) => {
    const found = names.of(code)
    return found ? [{ code, name: found }] : []
  })
}

function nameOfZone(zone: string): string {
  return new Intl.DateTimeFormat('en-GB', { timeZone: zone, timeZoneName: 'longGeneric' }).formatToParts(new Date()).find((p) => p.type === 'timeZoneName')?.value ?? ''
}

export function readReferenceData(kind: ReferenceKind): ReferenceEntry[] {
  switch (kind) {
    case 'countries':
      return name('region', pairs.map((p) => p.toUpperCase()).filter((c) => !noCountries.has(c) && new Intl.Locale('und', { region: c }).maximize().region === c))
    case 'currencies':
      return name('currency', Intl.supportedValuesOf('currency'))
    case 'languages':
      return name('language', pairs)
    case 'time-zones':
      return Intl.supportedValuesOf('timeZone').map((code) => ({ code, name: nameOfZone(code) }))
  }
}
