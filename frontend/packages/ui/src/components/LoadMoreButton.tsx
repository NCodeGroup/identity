import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import { Waiting } from './Waiting.js';

export type LoadMoreButtonProps = {
  readonly hasMore: boolean;
  readonly isLoading: boolean;
  readonly onLoadMore: () => void;
  readonly testId?: string;
};

/**
 * Stateless control below a paged list that fetches the next page. It renders nothing once every page is loaded, and
 * while a page is loading it is disabled and says so beside the key.
 */
export function LoadMoreButton({
  hasMore,
  isLoading,
  onLoadMore,
  testId = 'load-more',
}: LoadMoreButtonProps) {
  if (!hasMore) {
    return null;
  }
  return (
    <Box sx={{ display: 'flex', justifyContent: 'center', alignItems: 'center', gap: 2, py: 1 }}>
      <Button variant="outlined" data-testid={testId} disabled={isLoading} onClick={onLoadMore}>
        Load more
      </Button>
      {isLoading ? <Waiting>Loading more</Waiting> : null}
    </Box>
  );
}
