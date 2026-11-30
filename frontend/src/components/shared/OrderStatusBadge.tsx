import { Badge, type BadgeTone } from '@/components/ui/Badge'
import type { OrderStatus } from '@/types/api'

const tones: Record<OrderStatus, BadgeTone> = {
  Pending: 'warning',
  Confirmed: 'info',
  Processing: 'info',
  Shipped: 'primary',
  Delivered: 'success',
  Cancelled: 'neutral',
}

export function OrderStatusBadge({ status }: { status: OrderStatus }) {
  return <Badge tone={tones[status]}>{status}</Badge>
}
