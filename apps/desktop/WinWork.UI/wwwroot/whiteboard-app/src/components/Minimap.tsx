import { useEffect, useRef } from 'react';

interface MinimapProps {
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  excalidrawAPI: any;
}

export function Minimap({ excalidrawAPI }: MinimapProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const draw = () => {
      const canvas = canvasRef.current;
      if (!canvas) return;
      const ctx = canvas.getContext('2d');
      if (!ctx) return;
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const elements = excalidrawAPI.getSceneElements().filter((el: any) => !el.isDeleted);
      if (elements.length === 0) { ctx.clearRect(0, 0, canvas.width, canvas.height); return; }

      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const xs = elements.map((el: any) => el.x as number);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const ys = elements.map((el: any) => el.y as number);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const x2s = elements.map((el: any) => (el.x + (el.width ?? 0)) as number);
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      const y2s = elements.map((el: any) => (el.y + (el.height ?? 0)) as number);
      const minX = Math.min(...xs); const minY = Math.min(...ys);
      const maxX = Math.max(...x2s); const maxY = Math.max(...y2s);
      const sceneW = maxX - minX || 1;
      const sceneH = maxY - minY || 1;
      const scale = Math.min(canvas.width / sceneW, canvas.height / sceneH) * 0.9;

      ctx.clearRect(0, 0, canvas.width, canvas.height);
      ctx.save();
      const offsetX = (canvas.width - sceneW * scale) / 2 - minX * scale;
      const offsetY = (canvas.height - sceneH * scale) / 2 - minY * scale;
      ctx.translate(offsetX, offsetY);
      ctx.scale(scale, scale);

      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      for (const el of elements as any[]) {
        ctx.fillStyle = el.backgroundColor === 'transparent' ? '#555' : (el.backgroundColor ?? '#555');
        ctx.fillRect(el.x, el.y, el.width ?? 10, el.height ?? 10);
      }
      ctx.restore();
    };

    const interval = setInterval(draw, 500);
    return () => clearInterval(interval);
  }, [excalidrawAPI]);

  const handleClick = (e: React.MouseEvent<HTMLCanvasElement>) => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const rect = canvas.getBoundingClientRect();
    const nx = (e.clientX - rect.left) / rect.width;
    const ny = (e.clientY - rect.top) / rect.height;
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const elements = excalidrawAPI.getSceneElements().filter((el: any) => !el.isDeleted);
    if (elements.length === 0) return;
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const xs = elements.map((el: any) => el.x as number);
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const ys = elements.map((el: any) => el.y as number);
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const x2s = elements.map((el: any) => (el.x + (el.width ?? 0)) as number);
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const y2s = elements.map((el: any) => (el.y + (el.height ?? 0)) as number);
    const minX = Math.min(...xs); const minY = Math.min(...ys);
    const maxX = Math.max(...x2s); const maxY = Math.max(...y2s);
    const targetX = minX + nx * (maxX - minX);
    const targetY = minY + ny * (maxY - minY);
    excalidrawAPI.scrollToContent({ x: targetX, y: targetY, width: 200, height: 200 }, { animate: true });
  };

  return (
    <canvas
      ref={canvasRef}
      className="wb-minimap"
      width={140}
      height={90}
      title="Minimap — click to navigate"
      onClick={handleClick}
    />
  );
}
