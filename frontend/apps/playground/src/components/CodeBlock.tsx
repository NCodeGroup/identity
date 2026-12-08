import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';

export type CodeBlockProps = {
  /** Optional caption shown above the block. */
  readonly label?: string;
  /** The text to display in the code style (a URL, token, or JSON document). */
  readonly value: string;
  /** Marks the content as a secret, such as a token, so it is set in the listing's literal ink. */
  readonly sensitive?: boolean;
};

/**
 * Stateless block in the theme's code style for a URL, token, or JSON document, on the field of a listing:
 * `code-surface` edged by `code-border`. A sensitive value is set in `code-literal`, as a secret shown once is, and any
 * other in `code-text` (NCode Brand's ADR-1026). Wraps long values and preserves whitespace so the artifact is legible
 * without truncation. Prop-driven so it renders in isolation.
 */
export function CodeBlock({ label, value, sensitive = false }: CodeBlockProps) {
  return (
    <Box>
      {label ? (
        <Typography variant="caption" component="div" gutterBottom sx={{ color: 'text.secondary' }}>
          {label}
        </Typography>
      ) : null}
      <Box
        component="pre"
        data-testid="code-block"
        sx={{
          m: 0,
          p: 1.5,
          borderRadius: 1,
          typography: 'code',
          whiteSpace: 'pre-wrap',
          wordBreak: 'break-all',
          overflowX: 'auto',
          bgcolor: 'instrument.code-surface',
          border: '1px solid',
          borderColor: 'instrument.code-border',
          color: sensitive ? 'instrument.code-literal' : 'instrument.code-text',
        }}
      >
        {value}
      </Box>
    </Box>
  );
}
