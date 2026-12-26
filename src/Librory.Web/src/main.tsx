import React from 'react'
import ReactDOM from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import App from './App'
import './index.css'
import { AuthSessionProvider } from '@/auth/AuthSessionContext'
import { LanguageRoot } from '@/i18n/LanguageRoot'
import { ThemeRoot } from '@/theme/ThemeRoot'

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <BrowserRouter>
      <ThemeRoot>
        <AuthSessionProvider>
          <LanguageRoot>
            <App />
          </LanguageRoot>
        </AuthSessionProvider>
      </ThemeRoot>
    </BrowserRouter>
  </React.StrictMode>,
)
