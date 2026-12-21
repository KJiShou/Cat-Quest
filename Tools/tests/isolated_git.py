import os
import subprocess


def fixture_environment():
    """Keep a caller's alternate index, worktree or object store out of test repos."""
    local = subprocess.check_output(["git", "rev-parse", "--local-env-vars"], text=True)
    excluded = set(local.splitlines())
    return {key: value for key, value in os.environ.items() if key not in excluded}
