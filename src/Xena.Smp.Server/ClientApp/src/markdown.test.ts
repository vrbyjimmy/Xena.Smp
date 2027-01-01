import { mount } from '@vue/test-utils'
import { expect, test } from 'vitest'
import { application } from './application'
import SystemMessageBox from './components/SystemMessageBox.vue'
import { parseMarkdown } from './markdown'

const html = (message: string) => mount(SystemMessageBox, { props: { message: { type: 'info', message } } }).get('.message').element.innerHTML

test('a message has paragraphs, lists, links and emphasis', () => {
  expect(html('# Title\nIt is **down** on *Sunday*,\nsee `log`.\n\n- one\n- [two](https://example.org/x)\n\n1. first')).toBe(
    '<p><strong>Title</strong></p><p>It is <strong>down</strong> on <em>Sunday</em>,<br>see <code>log</code>.</p>' +
      '<ul><li>one</li><li><a href="https://example.org/x" target="_blank" rel="noopener noreferrer">two</a></li></ul><ol><li>first</li></ol>',
  )
})

test('what is no Markdown stays as it is', () => {
  expect(html('2 * 3 * 4 and snake_case_name, https://example.org/a.')).toBe(
    '<p>2 * 3 * 4 and snake_case_name, <a href="https://example.org/a" target="_blank" rel="noopener noreferrer">https://example.org/a</a>.</p>',
  )
})

test('nothing in a message can run', () => {
  expect(html('<img src=x onerror=alert(1)> [x](javascript:alert(1))')).not.toMatch(/<img|<a/)
  expect(parseMarkdown('[x](data:text/html,1)')).toEqual([{ kind: 'paragraph', content: [{ kind: 'text', text: '[x](data:text/html,1)' }] }])
})

test('without Markdown the message is plain text', () => {
  application.systemMessageMarkdown = false
  try {
    expect(html('**a**')).toBe('<p>**a**</p>')
  } finally {
    application.systemMessageMarkdown = true
  }
})
