/**
 * Type validation and coercion for workflow connector connections.
 * Enforces LangFlow-style smart connectors with type checking and safe coercion.
 */

export type DataType = 'string' | 'number' | 'boolean' | 'object' | 'array' | 'any';

export type CompatibilityLevel = 'exact' | 'coercible' | 'incompatible';

/**
 * Exact type matches (no coercion needed).
 */
const EXACT_MATCHES: Record<DataType, DataType[]> = {
  'string': ['string', 'any'],
  'number': ['number', 'any'],
  'boolean': ['boolean', 'any'],
  'object': ['object', 'any'],
  'array': ['array', 'any'],
  'any': ['any'],
};

/**
 * Check if a source type can connect to a target type.
 * Returns the compatibility level: exact, coercible, or incompatible.
 *
 * @param sourceType - The output port type
 * @param targetType - The input port type
 * @returns CompatibilityLevel
 *
 * @example
 * isTypeCompatible('number', 'string') // => 'coercible' (number can be toString())
 * isTypeCompatible('string', 'number') // => 'incompatible'
 * isTypeCompatible('object', 'any') // => 'exact' (any accepts all)
 */
export function isTypeCompatible(sourceType: string, targetType: string): CompatibilityLevel {
  const src = (sourceType || 'any').toLowerCase() as DataType;
  const tgt = (targetType || 'any').toLowerCase() as DataType;

  // 'any' target accepts any source exactly
  if (tgt === 'any') return 'exact';

  // Exact matches
  if (EXACT_MATCHES[src]?.includes(tgt)) return 'exact';

  // Check if source can coerce to target
  // Coercible rules: any type → string (via JSON.stringify or toString)
  if (tgt === 'string') {
    return ['number', 'boolean', 'object', 'array'].includes(src) ? 'coercible' : 'incompatible';
  }

  // array → object (array is-a object in JSON)
  if (src === 'array' && tgt === 'object') return 'coercible';

  return 'incompatible';
}

/**
 * Check if a connection is allowed (exact or coercible).
 */
export function isConnectionAllowed(sourceType: string, targetType: string): boolean {
  const level = isTypeCompatible(sourceType, targetType);
  return level !== 'incompatible';
}

/**
 * Get a human-readable warning message for a coercible connection.
 */
export function getCoercionWarning(
  sourceName: string,
  sourceType: string,
  targetName: string,
  targetType: string
): string | null {
  const compatibility = isTypeCompatible(sourceType, targetType);

  if (compatibility === 'exact') return null;
  if (compatibility === 'incompatible') {
    return `Cannot connect ${sourceName} (${sourceType}) to ${targetName} (${targetType})`;
  }

  // coercible
  if (targetType === 'string') {
    return `${sourceName} (${sourceType}) will be converted to string`;
  }
  if (sourceType === 'array' && targetType === 'object') {
    return `Array will be converted to object`;
  }

  return null;
}

/**
 * Get the visual color for a data type.
 */
export function getTypeColor(type: string): string {
  switch ((type || 'any').toLowerCase()) {
    case 'string': return '#3b82f6'; // Blue
    case 'number': return '#10b981'; // Green
    case 'boolean': return '#f59e0b'; // Orange
    case 'object': return '#8b5cf6'; // Purple
    case 'array': return '#ec4899'; // Pink
    case 'any':
    default: return '#6b7280'; // Gray
  }
}

/**
 * Coerce a value from source type to target type.
 * Used at runtime when a coercible connection is executed.
 */
export function coerceValue(value: any, sourceType: string, targetType: string): any {
  const src = (sourceType || 'any').toLowerCase() as DataType;
  const tgt = (targetType || 'any').toLowerCase() as DataType;

  // Same type or target is 'any', no coercion needed
  if (src === tgt || tgt === 'any') return value;

  // Coerce to string
  if (tgt === 'string') {
    if (src === 'object' || src === 'array') {
      return JSON.stringify(value);
    }
    return String(value);
  }

  // Coerce array to object
  if (src === 'array' && tgt === 'object') {
    return value; // Arrays are objects in JavaScript
  }

  // No coercion possible
  return value;
}
