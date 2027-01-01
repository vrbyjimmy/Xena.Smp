import { computed, inject, onBeforeUnmount, onMounted, provide, reactive, ref, watch, type InjectionKey, type Ref } from 'vue'
import { onBeforeRouteLeave, onBeforeRouteUpdate } from 'vue-router'
import { ApiError, type ApiErrorItem } from './api'
import { session } from './session'
import { ask, attempt, messageOf } from './ui'

export interface FormErrors {
  items: ApiErrorItem[]
  /** The fields on the page; an error of another one is shown at the top. */
  fields: Map<string, number>
}

export const formErrorsKey: InjectionKey<FormErrors> = Symbol('form errors')

/** The errors a form shows, by the names of its fields. */
export function provideFormErrors() {
  const errors = reactive<FormErrors>({ items: [], fields: new Map() })
  provide(formErrorsKey, errors)
  const general = computed(() => errors.items.filter((e) => e.field === undefined || !errors.fields.has(e.field)))
  return {
    errors,
    general,
    clear: () => {
      errors.items = []
    },
    show: (e: unknown) => {
      // the login form appears by itself, and the form stays
      errors.items = e instanceof ApiError ? (e.has('NotLoggedIn') ? [] : [...e.errors]) : [{ code: 'Failed', message: messageOf(e) }]
    },
  }
}

/** The errors of one field. */
export function useFieldErrors(name: () => string | undefined) {
  const errors = inject(formErrorsKey, null)
  let registered: string | undefined
  const register = () => {
    registered = name()
    if (errors && registered !== undefined) {
      errors.fields.set(registered, (errors.fields.get(registered) ?? 0) + 1)
    }
  }
  const unregister = () => {
    if (errors && registered !== undefined) {
      const count = (errors.fields.get(registered) ?? 1) - 1
      if (count > 0) {
        errors.fields.set(registered, count)
      } else {
        errors.fields.delete(registered)
      }
    }
  }
  onMounted(register)
  onBeforeUnmount(unregister)

  // the number of a row changes when one before it is removed
  watch(name, () => {
    unregister()
    register()
  })
  return computed(() => errors?.items.filter((e) => e.field !== undefined && e.field === name()) ?? [])
}

/** What is entered in a form, and whether it was changed since it was loaded or saved. */
export function useModel<T extends object>(initial: T) {
  // a field that was typed in and emptied again is as empty as before
  const toText = (value: T) => JSON.stringify(value, (_, v: unknown) => (v === '' ? null : v))
  const model = ref(initial) as Ref<T>
  const saved = ref(toText(initial))
  return {
    model,
    isChanged: computed(() => toText(model.value) !== saved.value),
    set: (value: T) => {
      model.value = value
      saved.value = toText(value)
    },
  }
}

/** Loads a page again that failed because the login had ended, once there is one. */
export function reloadAfterLogin(hasFailed: () => boolean, load: () => unknown): void {
  watch(() => session.user, (user) => {
    if (user && hasFailed()) {
      void load()
    }
  })
}

/** Loads what a page needs beside its records, again after a login when it failed. */
export function useExtra(load: () => Promise<unknown>): void {
  let hasFailed = false
  const run = async () => {
    hasFailed = !(await attempt(load))
  }
  onMounted(run)
  reloadAfterLogin(() => hasFailed, run)
}

/** Asks before the page with changes is left. */
export function guardChanges(isChanged: () => boolean, text = 'What you changed on this page is not saved.'): void {
  const canLeave = async () =>
    !isChanged() || (await ask({ title: 'Leave without saving?', text, action: 'Leave', isDangerous: true })) !== null
  onBeforeRouteLeave(canLeave)
  onBeforeRouteUpdate(canLeave)
  const onUnload = (e: BeforeUnloadEvent) => {
    if (isChanged()) {
      e.preventDefault()
    }
  }
  onMounted(() => window.addEventListener('beforeunload', onUnload))
  onBeforeUnmount(() => window.removeEventListener('beforeunload', onUnload))
}
