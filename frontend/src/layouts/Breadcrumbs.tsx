import { Link, useMatches } from 'react-router-dom'
import { ChevronRight } from 'lucide-react'
import type { RouteHandle } from './route-handle'

/** Breadcrumbs derived from the matched routes' titles, e.g. Dashboard › Orders › Order details. */
export function Breadcrumbs() {
  const matches = useMatches()
  const crumbs = matches
    .map((match) => ({ title: (match.handle as RouteHandle | undefined)?.title, path: match.pathname }))
    .filter((crumb): crumb is { title: string; path: string } => Boolean(crumb.title))
    // Index routes repeat their parent's path; keep one crumb per path.
    .filter((crumb, index, all) => all.findIndex((c) => c.path.replace(/\/$/, '') === crumb.path.replace(/\/$/, '')) === index)

  const trail = crumbs[0]?.path === '/dashboard' ? crumbs : [{ title: 'Dashboard', path: '/dashboard' }, ...crumbs]
  if (trail.length < 2) return null

  return (
    <nav aria-label="Breadcrumb" className="mb-3">
      <ol className="flex flex-wrap items-center gap-1 text-xs text-ink-subtle">
        {trail.map((crumb, index) => {
          const last = index === trail.length - 1
          return (
            <li key={crumb.path} className="flex items-center gap-1">
              {last ? (
                <span aria-current="page" className="font-medium text-ink-muted">
                  {crumb.title}
                </span>
              ) : (
                <>
                  <Link to={crumb.path} className="hover:text-ink hover:underline">
                    {crumb.title}
                  </Link>
                  <ChevronRight className="size-3" aria-hidden />
                </>
              )}
            </li>
          )
        })}
      </ol>
    </nav>
  )
}
