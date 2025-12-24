import { Component } from 'react';
import type { ReactNode, ErrorInfo } from 'react';
import styles from './ErrorBoundary.module.css';

interface ErrorBoundaryProps {
  /** Child components to wrap */
  children: ReactNode;
  /** Custom fallback UI (optional) */
  fallback?: ReactNode | ((error: Error, reset: () => void) => ReactNode);
  /** Callback when error is caught */
  onError?: (error: Error, errorInfo: ErrorInfo) => void;
  /** Maximum retry attempts before forcing reload */
  maxRetries?: number;
}

interface ErrorBoundaryState {
  hasError: boolean;
  error: Error | null;
  errorInfo: ErrorInfo | null;
  retryCount: number;
}

class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  constructor(props: ErrorBoundaryProps) {
    super(props);
    this.state = {
      hasError: false,
      error: null,
      errorInfo: null,
      retryCount: 0,
    };
  }

  static getDerivedStateFromError(error: Error): Partial<ErrorBoundaryState> {
    return { hasError: true, error };
  }

  componentDidCatch(error: Error, errorInfo: ErrorInfo) {
    // Log to console in development
    console.error('ErrorBoundary caught:', error, errorInfo);
    
    // Notify parent component if callback provided
    this.props.onError?.(error, errorInfo);
    
    // Could add external error reporting here (e.g., Sentry, AppInsights)
    this.reportError(error, errorInfo);
    
    this.setState({ error, errorInfo });
  }

  /**
   * Report error to external service (stub for future integration)
   */
  private reportError(error: Error, errorInfo: ErrorInfo) {
    // Future: Send to telemetry service
    // Example: window.appInsights?.trackException({ error, properties: { componentStack: errorInfo.componentStack } });
    
    // For now, store in sessionStorage for debugging
    try {
      const errorLog = {
        message: error.message,
        stack: error.stack,
        componentStack: errorInfo.componentStack,
        timestamp: new Date().toISOString(),
        url: window.location.href,
      };
      sessionStorage.setItem('lastError', JSON.stringify(errorLog));
    } catch {
      // Ignore storage errors
    }
  }

  handleReload = () => {
    window.location.reload();
  };

  handleReset = () => {
    const maxRetries = this.props.maxRetries ?? 3;
    const newRetryCount = this.state.retryCount + 1;
    
    if (newRetryCount >= maxRetries) {
      // Force reload after max retries to prevent infinite loops
      console.warn(`Max retries (${maxRetries}) reached, forcing reload`);
      this.handleReload();
      return;
    }
    
    this.setState({
      hasError: false,
      error: null,
      errorInfo: null,
      retryCount: newRetryCount,
    });
  };

  render() {
    const { hasError, error, errorInfo, retryCount } = this.state;
    const { children, fallback, maxRetries = 3 } = this.props;

    if (hasError && error) {
      // Custom fallback UI
      if (fallback) {
        if (typeof fallback === 'function') {
          return <>{fallback(error, this.handleReset)}</>;
        }
        return <>{fallback}</>;
      }

      // Default error UI
      return (
        <div className={styles.container}>
          <div className={styles.card}>
            <h1 className={styles.title}>
              ⚠️ Something went wrong
            </h1>
            
            <p className={styles.message}>
              The workflow designer encountered an unexpected error.
            </p>
            
            <details className={styles.details}>
              <summary className={styles.summary}>
                Error Details
              </summary>
              <div className={styles.detailsContent}>
                <strong className={styles.label}>Error:</strong>
                <pre className={styles.errorText}>
                  {error.message || error.toString()}
                </pre>
                
                {error.stack && (
                  <>
                    <strong className={styles.label}>Stack Trace:</strong>
                    <pre className={styles.stackTrace}>
                      {error.stack}
                    </pre>
                  </>
                )}
                
                {errorInfo?.componentStack && (
                  <>
                    <strong className={styles.label}>Component Stack:</strong>
                    <pre className={styles.componentStack}>
                      {errorInfo.componentStack}
                    </pre>
                  </>
                )}
              </div>
            </details>
            
            <div className={styles.actions}>
              <button
                onClick={this.handleReset}
                className={styles.primaryButton}
                disabled={retryCount >= maxRetries - 1}
              >
                Try Again {retryCount > 0 && `(${maxRetries - retryCount} left)`}
              </button>
              
              <button
                onClick={this.handleReload}
                className={styles.secondaryButton}
              >
                Reload Page
              </button>
            </div>
            
            {retryCount > 0 && (
              <p className={styles.retryWarning}>
                Retry attempt {retryCount} of {maxRetries}
              </p>
            )}
          </div>
        </div>
      );
    }

    return children;
  }
}

export default ErrorBoundary;
