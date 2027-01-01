import { mount } from '@vue/test-utils'
import { expect, test } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { ApiError } from '../api'
import { provideFormErrors } from '../form'
import FieldRow from './FieldRow.vue'
import IdentifierFields from './IdentifierFields.vue'
import QrCode from './QrCode.vue'

test('an error is shown at its field, and above the form when the field is not there', async () => {
  let form!: ReturnType<typeof provideFormErrors>
  const isShown = ref(true)
  const page = mount(
    defineComponent(() => {
      form = provideFormErrors()
      return () => (isShown.value ? h(FieldRow, { label: 'URL', name: 'url', help: 'Help' }, { default: ({ field }: { field: object }) => h('input', field) }) : null)
    }),
  )
  await nextTick()
  form.show(new ApiError(400, [{ code: 'Required', message: 'Missing', field: 'url' }, { code: 'X', message: 'Other', field: 'nothing' }, { code: 'Y', message: 'None' }]))
  await nextTick()
  const input = page.get('input')
  expect(input.attributes('aria-invalid')).toBe('true')
  expect(input.attributes('aria-describedby')!.split(' ').map((id) => page.get('#' + id).text())).toEqual(['Help', 'Missing'])
  expect(page.get('label').attributes('for')).toBe(input.attributes('id'))
  expect(form.general.value.map((e) => e.message)).toEqual(['Other', 'None'])
  isShown.value = false
  await nextTick()
  expect(form.general.value).toHaveLength(3)
})

test('a pasted identifier with its scheme is split', async () => {
  const model = { scheme: 'busdox-docid-qns', value: '' }
  const fields = mount(IdentifierFields, { props: { label: 'Document type ID', name: 'documentType', options: { default: null, isMandatory: true }, modelValue: model } })
  const paste = async (text: string) => {
    const event = Object.assign(new Event('paste', { cancelable: true }), { clipboardData: { getData: () => text } })
    fields.findAll('input')[1]!.element.dispatchEvent(event)
    await nextTick()
    return event.defaultPrevented
  }
  expect(await paste('urn:oasis:xsd:Invoice-2::Invoice##1::2.1')).toBe(false)
  expect(await paste('peppol-doctype-wildcard::urn:x::Invoice##1::2.1 ')).toBe(true)
  expect(fields.emitted('update:modelValue')).toEqual([[{ scheme: 'peppol-doctype-wildcard', value: 'urn:x::Invoice##1::2.1' }]])
})

test('the QR code is drawn with its border', () => {
  const svg = mount(QrCode, { props: { text: 'otpauth://totp/x?secret=ABC', label: 'Code' } })
  const size = Number(svg.attributes('viewBox')!.split(' ')[2])
  expect((size - 8 - 17) % 4).toBe(0)
  expect(svg.get('path').attributes('d')).toMatch(/^M4 4h1v1h-1z/)
})
