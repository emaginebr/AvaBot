import { Routes, Route } from 'react-router-dom'
import { Toaster } from 'sonner'
import LandingPage from './pages/LandingPage'
import LoginPage from './pages/auth/LoginPage'
import RegisterPage from './pages/auth/RegisterPage'
import ForgotPasswordPage from './pages/auth/ForgotPasswordPage'
import ResetPasswordPage from './pages/auth/ResetPasswordPage'
import VerifyEmailPage from './pages/auth/VerifyEmailPage'
import FirstAgentWizardPage from './pages/admin/FirstAgentWizardPage'
import ProtectedRoute from './components/common/ProtectedRoute'
import AdminLayout from './components/admin/AdminLayout'
import DashboardPage from './pages/admin/DashboardPage'
import AgentListPage from './pages/admin/AgentListPage'
import AgentFormPage from './pages/admin/AgentFormPage'
import AgentSettingsPage from './pages/admin/AgentSettingsPage'
import AgentAppearancePage from './pages/admin/AgentAppearancePage'
import AgentSecurityPage from './pages/admin/AgentSecurityPage'
import AiModelsPage from './pages/admin/AiModelsPage'
import AiTokensPage from './pages/admin/AiTokensPage'
import SessionListPage from './pages/admin/SessionListPage'
import SessionDetailPage from './pages/admin/SessionDetailPage'
import KnowledgeFilesPage from './pages/admin/KnowledgeFilesPage'
import KnowledgeSearchPage from './pages/admin/KnowledgeSearchPage'
import AgentTestPage from './pages/admin/AgentTestPage'
import TelegramBotPage from './pages/admin/TelegramBotPage'
import WhatsappPage from './pages/admin/WhatsappPage'
import PowerBIPage from './pages/admin/PowerBIPage'
import McpPage from './pages/admin/McpPage'
import AccountPage from './pages/admin/AccountPage'
import AgentMembersPage from './pages/admin/AgentMembersPage'
import PlanPage from './pages/admin/PlanPage'
import CheckoutPage from './pages/admin/CheckoutPage'
import ChangeCardPage from './pages/admin/ChangeCardPage'
import PurchasesPage from './pages/admin/PurchasesPage'
import InvitePage from './pages/InvitePage'
import ChatPage from './pages/chat/ChatPage'
import AbipescaPage from './pages/AbipescaPage'
import NotFoundPage from './components/common/NotFoundPage'

const App = () => {
  return (
    <>
    <Toaster position="bottom-right" richColors />
    <Routes>
      {/* Public routes */}
      <Route path="/" element={<LandingPage />} />
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/esqueci-senha" element={<ForgotPasswordPage />} />
      <Route path="/redefinir-senha" element={<ResetPasswordPage />} />
      <Route path="/convite/:token" element={<InvitePage />} />
      <Route path="/chat/:slug" element={<ChatPage />} />
      <Route path="/abipesca" element={<AbipescaPage />} />

      {/* Feature 036: confirmação do e-mail (aceita a conta pendente) */}
      <Route element={<ProtectedRoute allowPendingEmail />}>
        <Route path="/confirmar-email" element={<VerifyEmailPage />} />
      </Route>

      {/* Protected admin routes */}
      <Route element={<ProtectedRoute />}>
        {/* Feature 036: wizard do primeiro agente, em layout próprio (sem o menu lateral) */}
        <Route path="/admin/comecar" element={<FirstAgentWizardPage />} />
        <Route element={<AdminLayout />}>
          <Route path="/admin" element={<DashboardPage />} />
          <Route path="/admin/account" element={<AccountPage />} />
          <Route path="/admin/purchases" element={<PurchasesPage />} />
          <Route path="/admin/agents" element={<AgentListPage />} />
          <Route path="/admin/agents/new" element={<AgentFormPage />} />
          <Route path="/admin/agents/:id/edit" element={<AgentFormPage />} />
          <Route path="/admin/settings" element={<AgentSettingsPage />} />
          <Route path="/admin/appearance" element={<AgentAppearancePage />} />
          <Route path="/admin/security" element={<AgentSecurityPage />} />
          <Route path="/admin/ai-models" element={<AiModelsPage />} />
          <Route path="/admin/tokens" element={<AiTokensPage />} />
          <Route path="/admin/members" element={<AgentMembersPage />} />
          <Route path="/admin/plan" element={<PlanPage />} />
          <Route path="/admin/plan/checkout" element={<CheckoutPage />} />
          <Route path="/admin/plan/cartao" element={<ChangeCardPage />} />
          <Route path="/admin/telegram" element={<TelegramBotPage />} />
          <Route path="/admin/whatsapp" element={<WhatsappPage />} />
          <Route path="/admin/powerbi" element={<PowerBIPage />} />
          <Route path="/admin/mcp" element={<McpPage />} />
          <Route path="/admin/sessions" element={<SessionListPage />} />
          <Route path="/admin/sessions/:sessionId" element={<SessionDetailPage />} />
          <Route path="/admin/knowledge/files" element={<KnowledgeFilesPage />} />
          <Route path="/admin/knowledge/search" element={<KnowledgeSearchPage />} />
          <Route path="/admin/knowledge/test" element={<AgentTestPage />} />
        </Route>
      </Route>

      <Route path="*" element={<NotFoundPage />} />
    </Routes>
    </>
  )
}

export default App
