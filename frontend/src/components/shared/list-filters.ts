import type { ListFilter } from './ResourceListPage'

/** `isActive` filter shared by users, products, categories and customers. */
export const activeFilter: ListFilter = {
  param: 'isActive',
  label: 'Statuses',
  options: [
    { value: 'true', label: 'Active' },
    { value: 'false', label: 'Inactive' },
  ],
}
