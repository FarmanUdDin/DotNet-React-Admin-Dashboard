import type { OrderStatus } from '@/types/api'

interface StatusAction {
  label: string
  title: string
  message: string
  tone: 'primary' | 'danger'
}

/** Wording for each transition. Which transitions are offered comes only from the server. */
export const statusActions: Record<OrderStatus, StatusAction> = {
  Pending: { label: 'Mark pending', title: 'Mark as pending?', message: 'The order returns to pending.', tone: 'primary' },
  Confirmed: {
    label: 'Confirm order',
    title: 'Confirm this order?',
    message: 'The order is accepted and counts towards revenue. Its items can no longer be changed.',
    tone: 'primary',
  },
  Processing: { label: 'Start processing', title: 'Start processing?', message: 'The order moves to fulfilment.', tone: 'primary' },
  Shipped: {
    label: 'Mark shipped',
    title: 'Mark as shipped?',
    message: 'After shipment the order can no longer be cancelled.',
    tone: 'primary',
  },
  Delivered: { label: 'Mark delivered', title: 'Mark as delivered?', message: 'The order is completed. This is final.', tone: 'primary' },
  Cancelled: {
    label: 'Cancel order',
    title: 'Cancel this order?',
    message: 'The ordered quantities are returned to stock and the order no longer counts as revenue. This cannot be undone.',
    tone: 'danger',
  },
}
