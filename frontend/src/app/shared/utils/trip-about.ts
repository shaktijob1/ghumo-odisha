import { TripAboutTag, TripInclusions } from '../../core/models/trip.model';

/** Circle as path data, so every icon is a plain list of paths. */
const c = (cx: number, cy: number, r: number) => `M${cx - r} ${cy}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0`;

/**
 * Icons for the "About this trip" chips and "Perfect for" tiles (24×24, stroked). Keys must match the
 * server's list in TripAbout.Icons — an unknown key is saved as "star".
 */
export const ABOUT_ICONS: Record<string, { label: string; paths: string[] }> = {
  users: { label: 'People / meetup', paths: ['M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2', c(9, 7, 4), 'M22 21v-2a4 4 0 0 0-3-3.87', 'M16 3.13a4 4 0 0 1 0 7.75'] },
  user: { label: 'Solo traveller', paths: ['M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2', c(12, 7, 4)] },
  friends: { label: 'Friends', paths: [c(7, 5, 2), c(17, 5, 2), 'M5 21v-5H4l1-6h4l1 6H9v5', 'M15 21v-5h-1l1-6h4l1 6h-1v5'] },
  pool: { label: 'Pool', paths: ['M2 20c1.5 0 2.5-1 4-1s2.5 1 4 1 2.5-1 4-1 2.5 1 4 1 2.5-1 4-1', 'M2 15.5c1.5 0 2.5-1 4-1s2.5 1 4 1 2.5-1 4-1 2.5 1 4 1 2.5-1 4-1', 'M8 12V5a2 2 0 0 1 4 0', 'M14 12V5a2 2 0 0 1 4 0', 'M8 8.5h6'] },
  music: { label: 'Music', paths: ['M9 18V5l12-2v13', c(6, 18, 3), c(18, 16, 3)] },
  trees: { label: 'Forest', paths: ['M10 10v.2A3 3 0 0 1 8.9 16H5a3 3 0 0 1-1-5.8V10a3 3 0 0 1 6 0Z', 'M7 16v6', 'M13 19v3', 'M12 19h8.3a1 1 0 0 0 .7-1.7L18 14h.3a1 1 0 0 0 .7-1.7L16 9h.2a1 1 0 0 0 .8-1.7L13 3l-1.4 1.5'] },
  mountain: { label: 'Hills', paths: ['m8 3 4 8 5-5 5 15H2L8 3z'] },
  beach: { label: 'Beach / sun', paths: [c(12, 10, 4), 'M12 2v2', 'M4.9 4.9l1.4 1.4', 'M19.1 4.9l-1.4 1.4', 'M2 18h20', 'M5 22h14'] },
  waterfall: { label: 'Waterfall', paths: ['M4 3h16', 'M7 3v9c0 3 2 4.5 5 4.5s5-1.5 5-4.5V3', 'M12 3v10', 'M3 21c2 0 2-1 4-1s2 1 4 1 2-1 4-1 2 1 4 1'] },
  fire: { label: 'Bonfire', paths: ['M8.5 14.5A2.5 2.5 0 0 0 11 12c0-1.38-.5-2-1-3-1.07-2.14-.22-4.05 2-6 .5 2.5 2 4.9 4 6.5 2 1.6 3 3.5 3 5.5a7 7 0 1 1-14 0c0-1.15.43-2.29 1-3a2.5 2.5 0 0 0 2.5 2.5z'] },
  tent: { label: 'Camping', paths: ['M3.5 21 14 3', 'M20.5 21 10 3', 'M15.5 21 12 15l-3.5 6', 'M2 21h20'] },
  food: { label: 'Meals', paths: ['M3 2v7c0 1.1.9 2 2 2h4a2 2 0 0 0 2-2V2', 'M7 2v20', 'M21 15V2a5 5 0 0 0-5 5v6c0 1.1.9 2 2 2h3Zm0 0v7'] },
  coffee: { label: 'Coffee', paths: ['M17 8h1a4 4 0 1 1 0 8h-1', 'M3 8h14v9a4 4 0 0 1-4 4H7a4 4 0 0 1-4-4Z', 'M6 2v2', 'M10 2v2', 'M14 2v2'] },
  bed: { label: 'Stay', paths: ['M2 4v16', 'M2 8h18a2 2 0 0 1 2 2v10', 'M2 17h20', 'M6 8v9'] },
  bus: { label: 'Vehicle', paths: ['M8 6v6', 'M15 6v6', 'M2 12h19.6', 'M18 18h3s.5-1.7.8-2.8c.1-.4.2-.8.2-1.2 0-.4-.1-.8-.2-1.2l-1.4-5C20.1 6.8 19.1 6 18 6H4a2 2 0 0 0-2 2v10h3', c(7, 18, 2), 'M9 18h5', c(16, 18, 2)] },
  camera: { label: 'Photos', paths: ['M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z', c(12, 13, 3)] },
  heart: { label: 'Heart', paths: ['M19 14c1.49-1.46 3-3.21 3-5.5A5.5 5.5 0 0 0 16.5 3c-1.76 0-3 .5-4.5 2-1.5-1.5-2.74-2-4.5-2A5.5 5.5 0 0 0 2 8.5c0 2.3 1.5 4.05 3 5.5l7 7Z'] },
  shield: { label: 'Safety', paths: ['M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z'] },
  star: { label: 'Star', paths: ['m12 2 3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l6.91-1.01L12 2z'] },
  sparkle: { label: 'Sparkle', paths: ['M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2z'] },
  temple: { label: 'Temple / heritage', paths: ['M3 21h18', 'M5 21V11', 'M19 21V11', 'M9 21v-6h6v6', 'M2 11h20', 'M12 2 4 7v4h16V7z'] },
};

export const ABOUT_ICON_KEYS = Object.keys(ABOUT_ICONS);

export function aboutIconPaths(key: string): string[] {
  return (ABOUT_ICONS[key] ?? ABOUT_ICONS['star']).paths;
}

/** Chips for the trip's ticked inclusions — the card's default, and the admin's "Add from inclusions". */
export function inclusionTags(inc: TripInclusions): TripAboutTag[] {
  const tags: TripAboutTag[] = [];
  const meals = [inc.breakfast && 'breakfast', inc.lunch && 'lunch', inc.dinner && 'dinner'].filter(Boolean) as string[];
  if (inc.swimmingPool) tags.push({ icon: 'pool', label: 'Pool party' });
  if (inc.musicalNight) tags.push({ icon: 'music', label: 'Music night' });
  if (inc.bonfire) tags.push({ icon: 'fire', label: 'Bonfire' });
  if (inc.camping) tags.push({ icon: 'tent', label: 'Camping' });
  if (meals.length > 0) {
    const text = meals.length === 1 ? meals[0] : meals.slice(0, -1).join(', ') + ' & ' + meals[meals.length - 1];
    tags.push({ icon: 'food', label: text.charAt(0).toUpperCase() + text.slice(1) });
  }
  if (inc.stay) tags.push({ icon: 'bed', label: 'AC stay' });
  if (inc.acVehicle) tags.push({ icon: 'bus', label: 'AC vehicle' });
  else if (inc.pushbackVehicle) tags.push({ icon: 'bus', label: 'Pushback vehicle' });
  if (inc.coordinator) tags.push({ icon: 'shield', label: 'Trip coordinator' });
  return tags;
}
