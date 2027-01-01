import { get, type FormOptions } from './api'

/** The configuration and settings the forms depend on. Read for every page: the settings change. */
export const loadFormOptions = () => get<FormOptions>('/form-options')
