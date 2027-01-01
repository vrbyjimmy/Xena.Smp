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

/** The text, or `null` when there is none. */
export function orNull(text: string | null): string | null {
  return text === null || text.trim() === '' ? null : text
}
