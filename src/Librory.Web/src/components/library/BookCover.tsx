import * as React from 'react'
import { BookOpen } from 'lucide-react'
import { cn } from '@/lib/utils'

export function BookCover({ url, className }: { url: string | null; className?: string }) {
  const [failedUrl, setFailedUrl] = React.useState<string | null>(null)
  const frame = cn('shrink-0 rounded-[var(--radius-md)] border border-[var(--border-subtle)]', className)

  if (!url || failedUrl === url) {
    return (
      <div aria-hidden="true" className={cn(frame, 'flex items-center justify-center bg-[var(--surface-sunken)]')}>
        <BookOpen className="h-5 w-5 text-[var(--text-tertiary)]" strokeWidth={1.5} />
      </div>
    )
  }

  return (
    <img
      src={url}
      alt=""
      loading="lazy"
      referrerPolicy="no-referrer"
      onError={() => setFailedUrl(url)}
      className={cn(frame, 'object-cover')}
    />
  )
}
