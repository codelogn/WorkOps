import { NavLink, Outlet, useNavigate } from 'react-router-dom';
import { useAuth } from '../contexts/AuthContext';
import {
  LayoutDashboard, Link2, Tags, AppWindow, Bell, Navigation, Settings,
  Users, Activity, Server, FileText, User, LogOut,
  Clock, Zap, StickyNote, RefreshCw, Cpu, Boxes, Workflow,
} from 'lucide-react';

export default function Layout() {
  const { user, logout } = useAuth();
  const navigate = useNavigate();

  const handleLogout = () => { logout(); navigate('/login'); };

  const userLinks = [
    { to: '/dashboard', icon: LayoutDashboard, label: 'Dashboard' },
    { to: '/links', icon: Link2, label: 'Links' },
    { to: '/tags', icon: Tags, label: 'Tags' },
    { to: '/apps', icon: AppWindow, label: 'Apps' },
    { to: '/component-types', icon: Cpu, label: 'Component Types' },
    { to: '/component-instances', icon: Boxes, label: 'Component Instances' },
    { to: '/reminders', icon: Clock, label: 'Reminders' },
    { to: '/notes', icon: StickyNote, label: 'Notes & Tasks' },
    { to: '/hotnavs', icon: Navigation, label: 'HotNavs' },
    { to: '/hotclicks', icon: Zap, label: 'Hotclicks' },
    { to: '/link-rules', icon: Workflow, label: 'Link Rules' },
    { to: '/notifications', icon: Bell, label: 'Notifications' },
    { to: '/sync', icon: RefreshCw, label: 'Sync' },
    { to: '/settings', icon: Settings, label: 'Settings' },
    { to: '/activity', icon: Activity, label: 'Activity Logs' },
  ];

  const adminLinks = [
    { to: '/admin/dashboard', icon: LayoutDashboard, label: 'Admin Dashboard' },
    { to: '/admin/users', icon: Users, label: 'Users' },
    { to: '/admin/logs', icon: FileText, label: 'Access Logs' },
    { to: '/admin/monitoring', icon: Server, label: 'Server Monitor' },
  ];

  return (
    <div className="app-layout">
      <aside className="sidebar">
        <div className="sidebar-logo"><span>⚡ WinWork</span></div>
        <nav className="sidebar-nav">
          <div className="sidebar-section">
            <div className="sidebar-section-title">Main</div>
            {userLinks.map(({ to, icon: Icon, label }) => (
              <NavLink key={to} to={to} className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}>
                <Icon /><span>{label}</span>
              </NavLink>
            ))}
          </div>
          {user?.is_admin && (
            <div className="sidebar-section">
              <div className="sidebar-section-title">Admin</div>
              {adminLinks.map(({ to, icon: Icon, label }) => (
                <NavLink key={to} to={to} className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}>
                  <Icon /><span>{label}</span>
                </NavLink>
              ))}
            </div>
          )}
          <div className="sidebar-section">
            <NavLink to="/profile" className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}>
              <User /><span>Profile</span>
            </NavLink>
          </div>
        </nav>
        <div className="sidebar-user">
          <div className="sidebar-user-name">{user?.username}</div>
          <div className="sidebar-user-role">{user?.is_admin ? 'Administrator' : 'User'}</div>
          <button className="sidebar-logout" onClick={handleLogout}><LogOut size={14} /> Sign out</button>
        </div>
      </aside>
      <main className="main-content">
        <Outlet />
      </main>
    </div>
  );
}
