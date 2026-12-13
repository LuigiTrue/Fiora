export function LogisticsIllustration() {
  return (
    <svg viewBox="0 0 450 260" className="logistics-art" fill="none" aria-hidden="true">
      <g stroke="currentColor" opacity=".15" strokeWidth="1">
        {Array.from({ length: 13 }, (_, i) => <path key={`a${i}`} d={`M${-100 + i * 38} 30 l380 220`} />)}
        {Array.from({ length: 13 }, (_, i) => <path key={`b${i}`} d={`M${80 + i * 38} 0 l-380 220`} />)}
      </g>
      <path d="M45 171 121 214 205 166 284 210 406 140" stroke="var(--accent)" strokeWidth="2" strokeDasharray="5 6" />
      <g fill="var(--accent)"><circle cx="45" cy="171" r="4" /><circle cx="406" cy="140" r="4" /></g>
      <g stroke="var(--primary)" strokeWidth="2" strokeLinejoin="round">
        <path d="m175 116 56-32 56 32-56 33Z" fill="var(--accent)" />
        <path d="m175 116 56 33v70l-56-32Z" fill="var(--illustration-front)" />
        <path d="m231 149 56-33v71l-56 32Z" fill="var(--illustration-side)" />
        <path d="m266 105 48-27 48 27-48 28Z" fill="var(--accent)" />
        <path d="m266 105 48 28v62l-48-27Z" fill="var(--illustration-front)" />
        <path d="m314 133 48-28v62l-48 28Z" fill="var(--illustration-side)" />
        <path d="m207 57 54-31 55 31-55 32Z" fill="var(--accent)" />
        <path d="m207 57 54 32v67l-54-31Z" fill="var(--illustration-front)" />
        <path d="m261 89 55-32v67l-55 32Z" fill="var(--illustration-side)" />
        <path d="m227 45 55 32 13-8-55-31Z" fill="var(--illustration-tape)" strokeWidth="1" />
        <path d="m282 77 13-8v21l-13 8Z" fill="var(--illustration-tape)" strokeWidth="1" />
        <path d="m189 160 16 9v7l-16-9Z" fill="var(--primary)" stroke="none" />
        <path d="m220 94 17 10v7l-17-10Z" fill="var(--primary)" stroke="none" />
        <path d="m283 152 16 9v7l-16-9Z" fill="var(--primary)" stroke="none" />
      </g>
      <g stroke="var(--accent)" opacity=".7" strokeWidth="1.5"><path d="M99 87v-9m-4 4h9M366 56v-9m-4 4h9M155 228v-9m-4 4h9" /></g>
    </svg>
  );
}
