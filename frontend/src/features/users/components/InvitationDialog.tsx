import { useState } from 'react'
import { Check, Copy } from 'lucide-react'
import { Button } from '@/components/ui/Button'
import { Dialog } from '@/components/ui/Dialog'
import { Alert } from '@/components/ui/Feedback'
import { formatDateTime } from '@/utils/format'
import type { PasswordSetup } from '../api'
import { invitationLink } from '../invitation'

/**
 * Shows a one-time invitation link. The token is only in this response: AdminFlow cannot show it
 * again (a new link can be generated, and only the newest unused one matters once used).
 */
export function InvitationDialog({ setup, onClose, created }: { setup: PasswordSetup | null; onClose: () => void; created?: boolean }) {
  const [copied, setCopied] = useState(false)
  if (!setup) return null
  const link = invitationLink(setup)

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(link)
      setCopied(true)
    } catch {
      setCopied(false)
    }
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={created ? 'User created: share the invitation' : 'New invitation link'}
      description={`Send this link to ${setup.email} through a trusted channel. They use it to choose their own password.`}
      footer={<Button onClick={onClose}>Done</Button>}
    >
      <div className="space-y-4">
        <label htmlFor="invitation-link" className="block text-sm font-medium text-ink">
          Invitation link
        </label>
        <div className="flex gap-2">
          <input
            id="invitation-link"
            readOnly
            value={link}
            onFocus={(e) => e.currentTarget.select()}
            className="h-10 min-w-0 flex-1 rounded-control border border-line-strong bg-surface-muted px-3 font-mono text-xs text-ink"
          />
          <Button variant="secondary" onClick={() => void copy()} icon={copied ? <Check className="size-4" aria-hidden /> : <Copy className="size-4" aria-hidden />}>
            {copied ? 'Copied' : 'Copy'}
          </Button>
        </div>
        <Alert tone="info">
          Valid until {formatDateTime(setup.expiresAtUtc)} and usable once. This link is shown only now; if it is lost or expires, generate a new one
          from the user&apos;s actions menu. Until it is used, the account has no password and cannot sign in.
        </Alert>
      </div>
    </Dialog>
  )
}
