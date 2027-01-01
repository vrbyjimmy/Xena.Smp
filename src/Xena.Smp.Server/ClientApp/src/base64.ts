/** The text in UTF-8 as Base64. */
export function encodeBase64(text: string): string {
  return btoa(Array.from(new TextEncoder().encode(text), (b) => String.fromCharCode(b)).join(''))
}

/** The text of Base64, also of that for URLs and with line breaks; throws when it is none, or no text in UTF-8. */
export function decodeBase64(base64: string): string {
  const text = base64.replace(/\s/g, '').replace(/-/g, '+').replace(/_/g, '/')
  return new TextDecoder('utf-8', { fatal: true }).decode(Uint8Array.from(atob(text), (c) => c.charCodeAt(0)))
}
