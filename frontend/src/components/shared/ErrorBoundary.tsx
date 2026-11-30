import { Component, type ErrorInfo, type ReactNode } from 'react'
import { ErrorState } from '@/components/ui/Feedback'

interface ErrorBoundaryProps {
  children: ReactNode
  /** Changing this value (e.g. the route path) clears a previous error. */
  resetKey?: string
}

interface ErrorBoundaryState {
  error: Error | null
  resetKey?: string
}

/** Catches rendering errors in a page so the shell (navigation, sign-out) keeps working. */
export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  override state: ErrorBoundaryState = { error: null, resetKey: this.props.resetKey }

  static getDerivedStateFromError(error: Error): Partial<ErrorBoundaryState> {
    return { error }
  }

  static getDerivedStateFromProps(props: ErrorBoundaryProps, state: ErrorBoundaryState): Partial<ErrorBoundaryState> | null {
    return props.resetKey !== state.resetKey ? { error: null, resetKey: props.resetKey } : null
  }

  override componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('Page error', error, info.componentStack)
  }

  override render() {
    if (this.state.error) {
      return (
        <ErrorState
          title="This page failed to load"
          message="An unexpected error occurred while displaying this page. Reload the page or try again later."
          onRetry={() => this.setState({ error: null })}
        />
      )
    }

    return this.props.children
  }
}
