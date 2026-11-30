// Where the map sits in the canvas. `zoom` is screen pixels per tile; (cx, cy) is the point of the
// map image (x right, y down, in tiles) at the centre of the canvas. The image is the map flipped:
// game y = 0 is the bottom row, image row = height - 1 - y.

export interface Viewport {
  zoom: number
  cx: number
  cy: number
}

export const MAX_ZOOM = 64

export function minZoom(mapW: number, mapH: number, viewW: number, viewH: number): number {
  return Math.min(1, fitZoom(mapW, mapH, viewW, viewH) / 4)
}

export function fitZoom(mapW: number, mapH: number, viewW: number, viewH: number, margin = 24): number {
  const z = Math.min((viewW - margin * 2) / mapW, (viewH - margin * 2) / mapH)
  return Math.max(0.01, z)
}

export function fit(mapW: number, mapH: number, viewW: number, viewH: number): Viewport {
  return { zoom: fitZoom(mapW, mapH, viewW, viewH), cx: mapW / 2, cy: mapH / 2 }
}

/** Screen point (canvas pixels) to image coordinates (tiles, fractional) */
export function screenToImage(v: Viewport, viewW: number, viewH: number, sx: number, sy: number): { ix: number; iy: number } {
  return { ix: (sx - viewW / 2) / v.zoom + v.cx, iy: (sy - viewH / 2) / v.zoom + v.cy }
}

/** Screen point to the game tile under it (may be off the map) */
export function screenToTile(v: Viewport, viewW: number, viewH: number, mapH: number, sx: number, sy: number): { x: number; y: number } {
  const { ix, iy } = screenToImage(v, viewW, viewH, sx, sy)
  return { x: Math.floor(ix), y: mapH - 1 - Math.floor(iy) }
}

/** Top-left screen position of image point (ix, iy) */
export function imageToScreen(v: Viewport, viewW: number, viewH: number, ix: number, iy: number): { sx: number; sy: number } {
  return { sx: (ix - v.cx) * v.zoom + viewW / 2, sy: (iy - v.cy) * v.zoom + viewH / 2 }
}

/** Zoom by `factor` keeping the image point under (sx, sy) where it is */
export function zoomAt(v: Viewport, viewW: number, viewH: number, sx: number, sy: number, factor: number, lo: number, hi = MAX_ZOOM): Viewport {
  const zoom = Math.max(lo, Math.min(hi, v.zoom * factor))
  const { ix, iy } = screenToImage(v, viewW, viewH, sx, sy)
  return { zoom, cx: ix - (sx - viewW / 2) / zoom, cy: iy - (sy - viewH / 2) / zoom }
}

/** Move by a screen-pixel drag */
export function pan(v: Viewport, dx: number, dy: number): Viewport {
  return { ...v, cx: v.cx - dx / v.zoom, cy: v.cy - dy / v.zoom }
}

/** Keep at least part of the map on screen */
export function clampView(v: Viewport, mapW: number, mapH: number): Viewport {
  return { ...v, cx: Math.max(0, Math.min(mapW, v.cx)), cy: Math.max(0, Math.min(mapH, v.cy)) }
}

/** The visible part of the image, in tiles (for the minimap's box) */
export function visibleRect(v: Viewport, viewW: number, viewH: number): { x: number; y: number; w: number; h: number } {
  const w = viewW / v.zoom
  const h = viewH / v.zoom
  return { x: v.cx - w / 2, y: v.cy - h / 2, w, h }
}
