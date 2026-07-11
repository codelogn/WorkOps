import { Routes, Route, Navigate } from 'react-router-dom';
import Layout from './components/Layout';
import ProtectedRoute from './components/ProtectedRoute';
import LoginPage from './pages/LoginPage';
import DashboardPage from './pages/DashboardPage';
import LinksPage from './pages/LinksPage';
import TagsPage from './pages/TagsPage';
import AppsPage from './pages/AppsPage';
import NotificationsPage from './pages/NotificationsPage';
import HotNavsPage from './pages/HotNavsPage';
import HotclicksPage from './pages/HotclicksPage';
import RemindersPage from './pages/RemindersPage';
import NotesPage from './pages/NotesPage';
import SyncPage from './pages/SyncPage';
import SettingsPage from './pages/SettingsPage';
import ActivityPage from './pages/ActivityPage';
import ProfilePage from './pages/ProfilePage';
import ComponentTypesPage from './pages/ComponentTypesPage';
import ComponentInstancesPage from './pages/ComponentInstancesPage';
import LinkRulesPage from './pages/LinkRulesPage';
import WhiteboardPage from './pages/WhiteboardPage';
import SpreadsheetPage from './pages/SpreadsheetPage';
import AdminDashboardPage from './pages/admin/AdminDashboardPage';
import AdminUsersPage from './pages/admin/AdminUsersPage';
import AdminLogsPage from './pages/admin/AdminLogsPage';
import AdminMonitoringPage from './pages/admin/AdminMonitoringPage';

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/whiteboards/:linkId" element={<ProtectedRoute><WhiteboardPage /></ProtectedRoute>} />
      <Route path="/spreadsheets/:linkId" element={<ProtectedRoute><SpreadsheetPage /></ProtectedRoute>} />
      <Route path="/" element={<ProtectedRoute><Layout /></ProtectedRoute>}>
        <Route index element={<Navigate to="/dashboard" replace />} />
        <Route path="dashboard" element={<DashboardPage />} />
        <Route path="links" element={<LinksPage />} />
        <Route path="tags" element={<TagsPage />} />
        <Route path="apps" element={<AppsPage />} />
        <Route path="notifications" element={<NotificationsPage />} />
        <Route path="hotnavs" element={<HotNavsPage />} />
        <Route path="hotclicks" element={<HotclicksPage />} />
        <Route path="reminders" element={<RemindersPage />} />
        <Route path="notes" element={<NotesPage />} />
        <Route path="sync" element={<SyncPage />} />
        <Route path="settings" element={<SettingsPage />} />
        <Route path="activity" element={<ActivityPage />} />
        <Route path="profile" element={<ProfilePage />} />
        <Route path="component-types" element={<ComponentTypesPage />} />
        <Route path="component-instances" element={<ComponentInstancesPage />} />
        <Route path="link-rules" element={<LinkRulesPage />} />
        <Route path="admin/dashboard" element={<ProtectedRoute requireAdmin><AdminDashboardPage /></ProtectedRoute>} />
        <Route path="admin/users" element={<ProtectedRoute requireAdmin><AdminUsersPage /></ProtectedRoute>} />
        <Route path="admin/logs" element={<ProtectedRoute requireAdmin><AdminLogsPage /></ProtectedRoute>} />
        <Route path="admin/monitoring" element={<ProtectedRoute requireAdmin><AdminMonitoringPage /></ProtectedRoute>} />
      </Route>
      <Route path="*" element={<Navigate to="/dashboard" replace />} />
    </Routes>
  );
}
