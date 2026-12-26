/** What an entry holds, as far as its name tells. It picks the icon and the colour of its tile. */
export type Kind = 'folder' | 'image' | 'video' | 'audio' | 'pdf' | 'document' | 'sheet' | 'slides' | 'archive' | 'code' | 'text' | 'other'

export const extensions: Record<Exclude<Kind, 'folder' | 'other'>, string[]> = {
  image: ['jpg', 'jpeg', 'png', 'gif', 'webp', 'avif', 'heic', 'heif', 'bmp', 'tif', 'tiff', 'svg', 'raw', 'cr2', 'nef', 'dng'],
  video: ['mp4', 'mkv', 'mov', 'avi', 'webm', 'm4v', 'wmv', 'mpg', 'mpeg', '3gp'],
  audio: ['mp3', 'flac', 'wav', 'ogg', 'opus', 'm4a', 'aac', 'wma', 'aiff'],
  pdf: ['pdf'],
  document: ['doc', 'docx', 'odt', 'rtf', 'pages'],
  sheet: ['xls', 'xlsx', 'ods', 'csv', 'numbers'],
  slides: ['ppt', 'pptx', 'odp', 'key'],
  archive: ['zip', '7z', 'rar', 'tar', 'gz', 'tgz', 'bz2', 'xz', 'zst', 'iso'],
  code: ['js', 'ts', 'cs', 'py', 'java', 'c', 'cpp', 'h', 'go', 'rs', 'sh', 'ps1', 'json', 'xml', 'yml', 'yaml', 'html', 'css', 'sql'],
  text: ['txt', 'md', 'log', 'ini', 'conf'],
}

const byExtension = new Map(Object.entries(extensions).flatMap(([kind, list]) => list.map((extension) => [extension, kind as Kind])))

export function kindOf(name: string, isFolder: boolean): Kind {
  if (isFolder) {
    return 'folder'
  }

  // A name starting with a dot, such as ".hidden", has no extension.
  const dot = name.lastIndexOf('.')
  return dot > 0 ? (byExtension.get(name.slice(dot + 1).toLowerCase()) ?? 'other') : 'other'
}
