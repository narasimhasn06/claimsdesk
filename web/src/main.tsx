import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createBrowserRouter, RouterProvider } from 'react-router'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { AuthProvider } from './lib/auth'
import AppLayout from './components/AppLayout'
import LoginPage from './pages/LoginPage'
import DashboardPage from './pages/DashboardPage'
import ClaimsPage from './pages/ClaimsPage'
import ClaimDetailPage from './pages/ClaimDetailPage'
import ReviewQueuePage from './pages/ReviewQueuePage'
import ReviewPage from './pages/ReviewPage'
import './index.css'
import SettingsPage from './pages/SettingsPage'
import ThankYouPage from './pages/ThankYouPage'
import ReceiptPage from './pages/ReceiptPage'
import ReportsPage from './pages/ReportsPage'
import AssistantPage from './pages/AssistantPage'

const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  { path: '/pay/thanks', element: <ThankYouPage /> },       // public: the patient lands here after paying
  { path: '/receipt/:id', element: <ReceiptPage /> },       // public: the link carries its own signature
  {
    element: <AppLayout />,
    children: [
      { path: '/', element: <DashboardPage /> },
      { path: '/claims', element: <ClaimsPage /> },
      { path: '/claims/:id', element: <ClaimDetailPage /> },
      { path: '/reports', element: <ReportsPage /> },
      { path: '/assistant', element: <AssistantPage /> },
      { path: '/review', element: <ReviewQueuePage /> },
      { path: '/review/:id', element: <ReviewPage /> },
      { path: '/settings', element: <SettingsPage /> },
    ],
  },
])

const queryClient = new QueryClient({ defaultOptions: { queries: { retry: 1, staleTime: 30_000 } } })

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>
  </StrictMode>,
)