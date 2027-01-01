// How values are shown.

const dateFormat = new Intl.DateTimeFormat('en-GB', { day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC' })
const timeFormat = new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeStyle: 'short' })

/** A day, or the day of a time, in UTC. */
export function formatDate(value: string | null | undefined): string {
  return value ? dateFormat.format(new Date(value)) : ''
}

/** A time in the time zone of the browser. */
export function formatTime(value: string | null | undefined): string {
  return value ? timeFormat.format(new Date(value)) : ''
}

export function formatPeriod(from: string | null, to: string | null): string {
  return from || to ? `${formatDate(from) || '…'} – ${formatDate(to) || '…'}` : 'unlimited'
}

export type Validity = 'valid' | 'future' | 'ended'

/** Whether something is valid now; it ends at the start of its last day (UTC). */
export function getValidity(from: string | null, to: string | null, now = new Date()): Validity {
  return from && new Date(from) > now ? 'future' : to && new Date(to) <= now ? 'ended' : 'valid'
}

export function plural(count: number, one: string, many = one + 's'): string {
  return `${count} ${count === 1 ? one : many}`
}

/** `scheme::value` as the two fields of a form; the value may have `::` too. */
export function splitIdentifier(id: string): { scheme: string | null; value: string } {
  const i = id.indexOf('::')
  return i < 0 ? { scheme: null, value: id } : { scheme: id.slice(0, i), value: id.slice(i + 2) }
}

/** The day `days` from now (UTC), as date fields have it. */
export function dayFromNow(days: number, now = new Date()): string {
  return new Date(now.getTime() + days * 86_400_000).toISOString().slice(0, 10)
}

/** How long something took. */
export function formatDuration(start: string, end: string): string {
  const seconds = Math.max(0, Math.round((Date.parse(end) - Date.parse(start)) / 1000))
  const parts = [[Math.floor(seconds / 3600), 'h'], [Math.floor(seconds / 60) % 60, 'min'], [seconds % 60, 's']] as const
  return parts.filter(([n]) => n > 0).map(([n, unit]) => `${n} ${unit}`).join(' ') || 'under 1 s'
}

/** What an entry of the audit trail did: `{"object type":[arguments]}`. */
export function describeAction(action: string | null): { object: string; details: string } {
  try {
    const [object, details] = Object.entries(JSON.parse(action ?? '') as Record<string, unknown>)[0] ?? ['', []]
    const values = Array.isArray(details) ? details : [details]
    return { object, details: values.filter((v) => v !== null && v !== '').map((v) => (typeof v === 'object' ? JSON.stringify(v) : String(v))).join(', ') }
  } catch {
    return { object: '', details: action ?? '' }
  }
}

/** The text, or `null` when there is none. */
export function orNull(text: string | null): string | null {
  return text === null || text.trim() === '' ? null : text
}
