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
  changePassword: (data) => api.put('/auth/change-password', data),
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
};

// ── Notifications ──
export const notificationsAPI = {
  list: (params) => api.get('/notifications', { params }),
  get: (id) => api.get(`/notifications/${id}`),
  create: (data) => api.post('/notifications', data),
  markRead: (id) => api.put(`/notifications/${id}/read`),
  markAllRead: () => api.put('/notifications/read-all'),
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
  get: (key) => api.get(`/settings/${key}`),
  set: (key, value) => api.put(`/settings/${key}`, { value }),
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
};
