-- Whether the window of a restore is open (0034) runs as its owner, so it is executed by the role app alone, the one whose writings fire the triggers that ask it, and by no role that
-- merely connects: PUBLIC loses the execution every function is born with.
REVOKE ALL ON FUNCTION public.restore_window_is_open() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.restore_window_is_open() TO app;
