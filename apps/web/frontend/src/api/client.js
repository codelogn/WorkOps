import axios from 'axios';

const api = axios.create({
  baseURL: '/api',
  headers: { 'Content-Type': 'application/json' },
});

// Attach access token
api.interceptors.request.use((config) => {
  const token = localStorage.getItem('access_token');
  if (token) config.headers.Authorization = `Bearer ${token}`;
  return config;
});

// Handle 401 → try refresh
api.interceptors.response.use(
  (res) => res,
  async (error) => {
    const orig = error.config;
    if (error.response?.status === 401 && !orig._retry) {
      orig._retry = true;
      const refresh = localStorage.getItem('refresh_token');
      if (refresh) {
        try {
          const { data } = await axios.post('/api/auth/refresh', {}, {
            headers: { Authorization: `Bearer ${refresh}` },
          });
          localStorage.setItem('access_token', data.access_token);
          orig.headers.Authorization = `Bearer ${data.access_token}`;
          return api(orig);
        } catch {
          localStorage.removeItem('access_token');
          localStorage.removeItem('refresh_token');
          window.location.href = '/login';
        }
      }
    }
    return Promise.reject(error);
  }
);

export default api;

// ── Auth ──
export const authAPI = {
  login: (username, password) => api.post('/auth/login', { username, password }),
  register: (data) => api.post('/auth/register', data),
  refresh: () => api.post('/auth/refresh'),
  me: () => api.get('/auth/me'),
  changePassword: (data) => api.post('/auth/change-password', data),
};

// ── Links ──
export const linksAPI = {
  list: (params) => api.get('/links', { params }),
  tree: () => api.get('/links/tree'),
  get: (id) => api.get(`/links/${id}`),
  create: (data) => api.post('/links', data),
  update: (id, data) => api.put(`/links/${id}`, data),
  delete: (id) => api.delete(`/links/${id}`),
  search: (q) => api.get('/links', { params: { search: q } }),
};

// ── Tags ──
export const tagsAPI = {
  list: () => api.get('/tags'),
  get: (id) => api.get(`/tags/${id}`),
  create: (data) => api.post('/tags', data),
  update: (id, data) => api.put(`/tags/${id}`, data),
  delete: (id) => api.delete(`/tags/${id}`),
};

// ── Apps ──
export const appsAPI = {
  list: () => api.get('/apps'),
  get: (id) => api.get(`/apps/${id}`),
  create: (data) => api.post('/apps', data),
  update: (id, data) => api.put(`/apps/${id}`, data),
  delete: (id) => api.delete(`/apps/${id}`),
  publish: (id, data) => api.post(`/apps/${id}/publish`, data),
  versions: (id) => api.get(`/apps/${id}/versions`),
  restoreVersion: (id, ver) => api.post(`/apps/${id}/restore/${ver}`),
  executions: (id, params) => api.get(`/apps/${id}/executions`, { params }),
};

// ── App Steps ──
export const appStepsAPI = {
  listForApp: (appId) => api.get(`/app-steps/app/${appId}`),
  create: (data) => api.post('/app-steps', data),
  update: (id, data) => api.put(`/app-steps/${id}`, data),
  delete: (id) => api.delete(`/app-steps/${id}`),
  listConnections: (appId) => api.get(`/app-steps/connections/app/${appId}`),
  createConnection: (data) => api.post('/app-steps/connections', data),
  deleteConnection: (id) => api.delete(`/app-steps/connections/${id}`),
};

// ── App Triggers ──
export const appTriggersAPI = {
  listForApp: (appId) => api.get(`/app-triggers/app/${appId}`),
  create: (data) => api.post('/app-triggers', data),
  update: (id, data) => api.put(`/app-triggers/${id}`, data),
  delete: (id) => api.delete(`/app-triggers/${id}`),
  toggle: (id) => api.post(`/app-triggers/${id}/enable`),
};

// ── Component Types ──
export const componentTypesAPI = {
  list: (params) => api.get('/component-types', { params }),
  get: (id) => api.get(`/component-types/${id}`),
  create: (data) => api.post('/component-types', data),
  update: (id, data) => api.put(`/component-types/${id}`, data),
  delete: (id) => api.delete(`/component-types/${id}`),
};

// ── Component Instances ──
export const componentInstancesAPI = {
  list: () => api.get('/component-instances'),
  get: (id) => api.get(`/component-instances/${id}`),
  create: (data) => api.post('/component-instances', data),
  update: (id, data) => api.put(`/component-instances/${id}`, data),
  delete: (id) => api.delete(`/component-instances/${id}`),
  versions: (id) => api.get(`/component-instances/${id}/versions`),
  rollback: (id, versionId) => api.post(`/component-instances/${id}/rollback/${versionId}`),
};

// ── Link Rules ──
export const linkRulesAPI = {
  list: (params) => api.get('/link-rules', { params }),
  get: (id) => api.get(`/link-rules/${id}`),
  create: (data) => api.post('/link-rules', data),
  update: (id, data) => api.put(`/link-rules/${id}`, data),
  delete: (id) => api.delete(`/link-rules/${id}`),
  toggle: (id) => api.post(`/link-rules/${id}/toggle`),
};

// ── Notifications ──
export const notificationsAPI = {
  list: (params) => api.get('/notifications', { params }),
  get: (id) => api.get(`/notifications/${id}`),
  create: (data) => api.post('/notifications', data),
  markRead: (id) => api.post(`/notifications/${id}/read`),
  markAllRead: () => api.post('/notifications/mark-all-read'),
  delete: (id) => api.delete(`/notifications/${id}`),
  unreadCount: () => api.get('/notifications/unread-count'),
};

// ── HotNavs ──
export const hotnavsAPI = {
  list: () => api.get('/hotnavs'),
  get: (id) => api.get(`/hotnavs/${id}`),
  create: (data) => api.post('/hotnavs', data),
  update: (id, data) => api.put(`/hotnavs/${id}`, data),
  delete: (id) => api.delete(`/hotnavs/${id}`),
};

// ── Settings ──
export const settingsAPI = {
  list: () => api.get('/settings'),
  get: (key) => api.get(`/settings/key/${key}`),
  set: (key, value) => api.post('/settings', { key, value }),
};

// ── Admin ──
export const adminAPI = {
  listUsers: () => api.get('/admin/users'),
  getUser: (id) => api.get(`/admin/users/${id}`),
  createUser: (data) => api.post('/admin/users', data),
  updateUser: (id, data) => api.put(`/admin/users/${id}`, data),
  deleteUser: (id) => api.delete(`/admin/users/${id}`),
};

// ── Monitoring ──
export const monitoringAPI = {
  accessLogs: (params) => api.get('/monitoring/access-logs', { params }),
  accessLogsSummary: (params) => api.get('/monitoring/access-logs/summary', { params }),
  serverInfo: () => api.get('/monitoring/server-info'),
  dashboard: () => api.get('/monitoring/dashboard'),
  userActivity: (userId, params) => api.get(`/monitoring/user-activity/${userId}`, { params }),
  myActivity: (params) => api.get('/monitoring/my-activity', { params }),
};

// ── Sync ──
export const syncAPI = {
  status: () => api.get('/sync/status'),
  lockStatus: () => api.get('/sync/lock/status'),
  activity: (params) => api.get('/sync/activity', { params }),
  errorLogs: (params) => api.get('/sync/error-logs', { params }),
  clearErrorLogs: () => api.delete('/sync/error-logs'),
  wipeAllData: () => api.delete('/sync/wipe-all-data'),
  exportData: () => api.get('/sync/full-export'),
  importData: (data) => api.post('/sync/web-import', data),
  resolveConflict: (data) => api.post('/sync/resolve-conflict', data),
};
