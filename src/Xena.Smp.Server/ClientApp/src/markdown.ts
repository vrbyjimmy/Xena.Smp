// The part of Markdown that a short message needs. The text becomes nodes, never HTML: nothing in it can run.

export type Inline = { kind: 'text' | 'strong' | 'em' | 'code'; text: string } | { kind: 'link'; text: string; url: string } | { kind: 'break' }

export type Block = { kind: 'paragraph' | 'heading'; content: Inline[] } | { kind: 'ul' | 'ol'; items: Inline[][] }

const inline = /`([^`]+)`|\*\*([^*]+)\*\*|__([^_]+)__|\*([^*\s][^*]*)\*|(?<![\w])_([^_\s][^_]*)_(?![\w])|\[([^\]]+)\]\(([^)\s]+)\)|(https?:\/\/[^\s<>]*[^\s<>.,;:!?)])|(\n)/g

function parseInline(text: string): Inline[] {
  const result: Inline[] = []
  let end = 0
  for (const m of text.matchAll(inline)) {
    if (m.index > end) {
      result.push({ kind: 'text', text: text.slice(end, m.index) })
    }

    end = m.index + m[0].length
    if (m[1] !== undefined) {
      result.push({ kind: 'code', text: m[1] })
    } else if (m[2] !== undefined || m[3] !== undefined) {
      result.push({ kind: 'strong', text: (m[2] ?? m[3])! })
    } else if (m[4] !== undefined || m[5] !== undefined) {
      result.push({ kind: 'em', text: (m[4] ?? m[5])! })
    } else if (m[7] !== undefined) {
      // no javascript: or data:
      result.push(/^(https?:\/\/|mailto:)/i.test(m[7]) ? { kind: 'link', text: m[6]!, url: m[7] } : { kind: 'text', text: m[0] })
    } else if (m[8] !== undefined) {
      result.push({ kind: 'link', text: m[8], url: m[8] })
    } else {
      result.push({ kind: 'break' })
    }
  }

  return end < text.length ? [...result, { kind: 'text', text: text.slice(end) }] : result
}

export function parseMarkdown(text: string): Block[] {
  const blocks: Block[] = []
  let paragraph: string[] = []
  let list: { kind: 'ul' | 'ol'; items: Inline[][] } | undefined
  const endParagraph = () => {
    if (paragraph.length > 0) {
      blocks.push({ kind: 'paragraph', content: parseInline(paragraph.join('\n')) })
      paragraph = []
    }
  }
  for (const line of text.replaceAll('\r\n', '\n').split('\n').map((l) => l.trim())) {
    const heading = /^#{1,6}\s+(.+)$/.exec(line)
    const item = /^(?:[-*+]|(\d+)[.)])\s+(.+)$/.exec(line)
    if (item) {
      endParagraph()
      const kind = item[1] === undefined ? 'ul' : 'ol'
      if (list?.kind !== kind) {
        blocks.push((list = { kind, items: [] }))
      }

      list.items.push(parseInline(item[2]!))
      continue
    }

    list = undefined
    if (heading) {
      endParagraph()
      blocks.push({ kind: 'heading', content: parseInline(heading[1]!) })
    } else if (line === '') {
      endParagraph()
    } else {
      paragraph.push(line)
    }
  }

  endParagraph()
  return blocks
}
