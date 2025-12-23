import { Component } from 'react';
import type { ReactNode, ErrorInfo } from 'react';

interface ErrorBoundaryProps {
  children: ReactNode;
}

interface ErrorBoundaryState {
  hasError: boolean;
  error: Error | null;
  errorInfo: ErrorInfo | null;
}

class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  constructor(props: ErrorBoundaryProps) {
    super(props);
    this.state = {
      hasError: false,
      error: null,
      errorInfo: null,
    };
  }

  static getDerivedStateFromError(error: Error): Partial<ErrorBoundaryState> {
    return { hasError: true, error };
  }

  componentDidCatch(error: Error, errorInfo: ErrorInfo) {
    console.error('Error Boundary caught an error:', error, errorInfo);
    this.setState({
      error,
      errorInfo,
    });
  }

  handleReload = () => {
    window.location.reload();
  };

  handleReset = () => {
    this.setState({
      hasError: false,
      error: null,
      errorInfo: null,
    });
  };

  render() {
    if (this.state.hasError) {
      return (
        <div style={{
          display: 'flex',
          flexDirection: 'column',
          alignItems: 'center',
          justifyContent: 'center',
          height: '100vh',
          backgroundColor: '#1e1e1e',
          color: '#ffffff',
          padding: '20px',
          fontFamily: 'Segoe UI, Tahoma, Geneva, Verdana, sans-serif'
        }}>
          <div style={{
            maxWidth: '600px',
            backgroundColor: '#2d2d30',
            border: '1px solid #3e3e42',
            borderRadius: '8px',
            padding: '30px',
            textAlign: 'center'
          }}>
            <h1 style={{ color: '#f44336', marginBottom: '20px', fontSize: '24px' }}>
              ⚠️ Something went wrong
            </h1>
            
            <p style={{ marginBottom: '20px', color: '#cccccc' }}>
              The workflow designer encountered an unexpected error. This has been logged.
            </p>
            
            {this.state.error && (
              <details style={{
                marginBottom: '20px',
                textAlign: 'left',
                backgroundColor: '#1e1e1e',
                padding: '15px',
                borderRadius: '4px',
                border: '1px solid #3e3e42'
              }}>
                <summary style={{ cursor: 'pointer', color: '#0078d4', marginBottom: '10px' }}>
                  Error Details
                </summary>
                <div style={{ marginTop: '10px' }}>
                  <strong style={{ color: '#f44336' }}>Error:</strong>
                  <pre style={{
                    whiteSpace: 'pre-wrap',
                    wordWrap: 'break-word',
                    fontSize: '12px',
                    color: '#cccccc',
                    marginTop: '5px'
                  }}>
                    {this.state.error.toString()}
                  </pre>
                  
                  {this.state.errorInfo && (
                    <>
                      <strong style={{ color: '#f44336', marginTop: '15px', display: 'block' }}>
                        Component Stack:
                      </strong>
                      <pre style={{
                        whiteSpace: 'pre-wrap',
                        wordWrap: 'break-word',
                        fontSize: '11px',
                        color: '#999',
                        marginTop: '5px',
                        maxHeight: '200px',
                        overflow: 'auto'
                      }}>
                        {this.state.errorInfo.componentStack}
                      </pre>
                    </>
                  )}
                </div>
              </details>
            )}
            
            <div style={{ display: 'flex', gap: '10px', justifyContent: 'center' }}>
              <button
                onClick={this.handleReset}
                style={{
                  padding: '10px 20px',
                  backgroundColor: '#0078d4',
                  color: 'white',
                  border: 'none',
                  borderRadius: '4px',
                  cursor: 'pointer',
                  fontSize: '14px',
                  fontWeight: '500'
                }}
                onMouseOver={(e) => e.currentTarget.style.backgroundColor = '#005a9e'}
                onMouseOut={(e) => e.currentTarget.style.backgroundColor = '#0078d4'}
              >
                Try Again
              </button>
              
              <button
                onClick={this.handleReload}
                style={{
                  padding: '10px 20px',
                  backgroundColor: '#3c3c3c',
                  color: 'white',
                  border: 'none',
                  borderRadius: '4px',
                  cursor: 'pointer',
                  fontSize: '14px',
                  fontWeight: '500'
                }}
                onMouseOver={(e) => e.currentTarget.style.backgroundColor = '#4c4c4c'}
                onMouseOut={(e) => e.currentTarget.style.backgroundColor = '#3c3c3c'}
              >
                Reload Page
              </button>
            </div>
          </div>
        </div>
      );
    }

    return this.props.children;
  }
}

export default ErrorBoundary;
