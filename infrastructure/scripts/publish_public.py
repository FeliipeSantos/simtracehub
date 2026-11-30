"""Builds the public repository from the last commit of this one, without its history.

    python infrastructure/scripts/publish_public.py <folder> --name NAME --email ID+user@users.noreply.github.com

Copies the files of HEAD to <folder> (created, or a previous output of this script), refuses to continue when something
looks like a secret or personal data, and records one commit with the given identity. It never pushes.
"""
import argparse
import os
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
MARK = ".simtrace-public"
FORBIDDEN_PATHS = re.compile(r"(^|/)(\.env|_reference|__pycache__|node_modules|bin|obj)(/|$)|\.(pyc|pem|pfx|key)$")
PATTERNS = {
    "private key": rb"BEGIN [A-Z ]*PRIVATE KEY",
    "GitHub token": rb"gh[pousr]_[A-Za-z0-9]{30,}",
    "AWS key": rb"AKIA[0-9A-Z]{16}",
    "JWT": rb"eyJ[A-Za-z0-9_-]{20,}\.eyJ",
    "Windows user path": rb"[A-Za-z]:[\\/]+Users[\\/]+\w+",
}
SECRET_NAMES = re.compile(r"PASS|KEY|SECRET|TOKEN|CONNECTION")


def git(*args, cwd=ROOT, **kw):
    return subprocess.run(["git", *args], cwd=cwd, check=True, capture_output=True, **kw).stdout


def private_values():
    """Values that must not leave: secrets of the local .env and the identities of the private history."""
    values = {}
    env = os.path.join(ROOT, ".env")
    if os.path.exists(env):
        for line in open(env, encoding="utf-8"):
            m = re.match(r"\s*([A-Za-z_0-9]+)\s*=\s*(.*)", line.strip())
            value = m and m[2].strip().strip("\"'")
            if value and len(value) >= 8 and SECRET_NAMES.search(m[1].upper()):
                values[".env " + m[1]] = value.encode()
    for email in set(git("log", "--all", "--format=%ae%n%ce").decode().split()):
        if not email.endswith("@users.noreply.github.com"):
            values["e-mail of the private history"] = email.encode()
    values["Windows user name"] = os.path.basename(os.path.expanduser("~")).encode()
    return values


def scan(folder):
    problems = []
    private = private_values()
    for base, _, files in os.walk(folder):
        for f in files:
            path = os.path.join(base, f)
            name = os.path.relpath(path, folder).replace("\\", "/")
            if FORBIDDEN_PATHS.search(name):
                problems.append(f"{name}: must not be published")
            data = open(path, "rb").read()
            for what, value in private.items():
                if re.search(rb"(?<![A-Za-z0-9])" + re.escape(value) + rb"(?![A-Za-z0-9])", data, re.I):
                    problems.append(f"{name}: {what}")
            if not f.endswith((".zip", ".bin", ".ico")):
                problems += [f"{name}: {what}" for what, rx in PATTERNS.items() if re.search(rx, data)]
    return problems


def difference(target):
    ours = set(git("ls-tree", "-r", "HEAD").decode().splitlines())
    theirs = set(git("ls-tree", "-r", git("write-tree", cwd=target).decode().strip(), cwd=target).decode().splitlines())
    return "\n".join("  " + line for line in sorted(ours ^ theirs)[:20])


def main():
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument("folder")
    a.add_argument("--name", required=True)
    a.add_argument("--email", required=True)
    a.add_argument("--message", default="Update")
    o = a.parse_args()
    if not o.email.endswith("@users.noreply.github.com"):
        sys.exit("Use the private address of GitHub (…@users.noreply.github.com): the e-mail of a commit is public.")
    target = os.path.abspath(o.folder)
    if os.path.commonpath([ROOT, target]) == ROOT:
        sys.exit("The folder must be outside this repository.")
    if git("status", "--porcelain").strip():
        sys.exit("There are changes not committed here: commit them first, only HEAD is published.")
    if os.path.isdir(target) and os.listdir(target) and not os.path.exists(os.path.join(target, ".git", MARK)):
        sys.exit("The folder is not empty and was not created by this script.")

    with tempfile.TemporaryDirectory() as temp:
        archive, tree = os.path.join(temp, "head.tar"), os.path.join(temp, "tree")
        # Exact bytes of the commit: no line ending conversion.
        git("-c", "core.autocrlf=false", "archive", "--format=tar", "-o", archive, "HEAD")
        with tarfile.open(archive) as t:
            t.extractall(tree, filter="data")
        for required in ("LICENSE", "NOTICE.md"):
            if not os.path.exists(os.path.join(tree, required)):
                sys.exit(f"{required} is missing.")
        problems = scan(tree)
        if problems:
            sys.exit("Nothing was written. Found:\n  " + "\n  ".join(sorted(set(problems))))

        if not os.path.isdir(os.path.join(target, ".git")):
            os.makedirs(target, exist_ok=True)
            git("init", "-q", "-b", "main", cwd=target)
            open(os.path.join(target, ".git", MARK), "w").close()
        for entry in os.listdir(target):
            if entry != ".git":
                path = os.path.join(target, entry)
                shutil.rmtree(path) if os.path.isdir(path) else os.remove(path)
        shutil.copytree(tree, target, dirs_exist_ok=True)

    git("config", "user.name", o.name, cwd=target)
    git("config", "user.email", o.email, cwd=target)
    git("config", "core.autocrlf", "false", cwd=target)
    git("add", "-A", cwd=target)
    if not git("status", "--porcelain", cwd=target).strip():
        print("Nothing changed since the last time.")
        return
    if git("write-tree", cwd=target) != git("rev-parse", "HEAD^{tree}"):
        sys.exit("The result differs from HEAD. Nothing was committed:\n" + difference(target))
    git("commit", "-q", "-m", o.message, cwd=target)
    print(git("log", "-1", "--stat=80", "--format=%h %an <%ae> %s", cwd=target).decode().splitlines()[0])
    print(f"Ready in {target}. Review it, then push it yourself.")


if __name__ == "__main__":
    main()
