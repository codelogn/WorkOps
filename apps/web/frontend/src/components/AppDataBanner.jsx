import { Monitor } from 'lucide-react';

export default function AppDataBanner({ text }) {
  return (
    <div className="app-data-banner">
      <Monitor />
      <span>{text || 'This data is synced from the WinWork desktop application'}</span>
    </div>
  );
}
