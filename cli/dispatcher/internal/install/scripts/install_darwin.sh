InstallDir='{{INSTALL_DIR}}'
ExpectedUloopPath='{{EXPECTED_ULOOP_PATH}}'
PathBlockStart="# >>> uloop PATH >>>"
PathBlockEnd="# <<< uloop PATH <<<"

normalize_path() {
    printf '%s' "$1" | sed 's:/*$::'
}

path_contains_install_dir() {
    normalized_install_dir=$(normalize_path "$InstallDir")
    old_ifs=$IFS
    IFS=:
    for entry in ${PATH:-}; do
        if [ "$(normalize_path "$entry")" = "$normalized_install_dir" ]; then
            IFS=$old_ifs
            return 0
        fi
    done
    IFS=$old_ifs
    return 1
}

prepend_current_path() {
    if path_contains_install_dir; then
        return
    fi
    PATH="$InstallDir:${PATH:-}"
    export PATH
}

detect_user_shell_name() {
    shell_path=${SHELL:-}
    if [ -z "$shell_path" ]; then
        echo ""
        return
    fi
    echo "${shell_path##*/}"
}

detect_bash_profile_path() {
    # Linux terminal emulators start bash as a non-login shell, which reads
    # ~/.bashrc and never ~/.bash_profile.
    if [ "$(uname -s)" = "Linux" ]; then
        echo "$HOME/.bashrc"
        return
    fi
    if [ -f "$HOME/.bash_profile" ]; then
        echo "$HOME/.bash_profile"
        return
    fi
    if [ -f "$HOME/.bash_login" ]; then
        echo "$HOME/.bash_login"
        return
    fi
    if [ -f "$HOME/.profile" ]; then
        echo "$HOME/.profile"
        return
    fi
    echo "$HOME/.bash_profile"
}

detect_zsh_profile_path() {
    if [ -n "${ZDOTDIR:-}" ]; then
        echo "$ZDOTDIR/.zshrc"
        return
    fi
    echo "$HOME/.zshrc"
}

detect_fish_profile_path() {
    if [ -n "${XDG_CONFIG_HOME:-}" ]; then
        echo "$XDG_CONFIG_HOME/fish/config.fish"
        return
    fi
    echo "$HOME/.config/fish/config.fish"
}

quote_for_shell_profile() {
    printf "'"
    printf '%s' "$1" | sed "s/'/'\\\\''/g"
    printf "'"
}

resolve_profile_write_path() {
    profile_path=$1
    if [ ! -L "$profile_path" ]; then
        echo "$profile_path"
        return
    fi

    link_target=$(readlink "$profile_path" 2>/dev/null || true)
    if [ -z "$link_target" ]; then
        echo "$profile_path"
        return
    fi

    case "$link_target" in
        /*)
            echo "$link_target"
            ;;
        *)
            profile_dir=${profile_path%/*}
            if [ "$profile_dir" = "$profile_path" ]; then
                echo "$link_target"
                return
            fi
            echo "$profile_dir/$link_target"
            ;;
    esac
}

# Prints the state of the uloop PATH block in a profile: missing (no start line),
# current (exactly one block holding exactly the expected line), unterminated
# (a start line with no end line before the next start or end of file), or stale
# (anything else). Returns non-zero when the profile cannot be read.
uloop_path_block_state() {
    profile=$1
    path_line=$2
    grep -q -x -F "$PathBlockStart" "$profile"
    grep_status=$?
    if [ "$grep_status" -eq 1 ]; then
        echo missing
        return 0
    fi
    if [ "$grep_status" -ne 0 ]; then
        return 1
    fi
    # The line goes through the environment because awk -v interprets
    # backslashes, which the quoted '\'' sequences contain.
    ULOOP_PATH_LINE="$path_line" awk -v start="$PathBlockStart" -v end="$PathBlockEnd" '
        $0 == start { if (inside) broken = 1; inside = 1; blocks++; lines = 0; same = 1; next }
        inside && $0 == end { inside = 0; if (lines != 1) same = 0; if (!same) differs = 1; next }
        inside { lines++; if ($0 != ENVIRON["ULOOP_PATH_LINE"]) same = 0; next }
        END {
            if (inside || broken) print "unterminated"
            else if (blocks == 1 && !differs) print "current"
            else print "stale"
        }
    ' "$profile" || return 1
}

# Replaces every uloop block with one current block at the first block's position,
# keeping all other lines. The temporary file copies the profile's permissions
# first so the final mv does not leave the profile with mktemp's 0600 mode.
replace_path_block() {
    profile_path=$1
    profile_write_path=$2
    profile_dir=$3
    path_line=$4

    tmp_path=$(mktemp "$profile_dir/.uloop_path.XXXXXX" 2>/dev/null || true)
    if [ -z "$tmp_path" ]; then
        echo "Could not create a temporary file for PATH setup." >&2
        return 1
    fi

    if ! cp -p "$profile_write_path" "$tmp_path" \
        || ! ULOOP_PATH_LINE="$path_line" awk -v start="$PathBlockStart" -v end="$PathBlockEnd" '
            $0 == start {
                if (!written) { print start; print ENVIRON["ULOOP_PATH_LINE"]; print end; written = 1 }
                skipping = 1; next
            }
            skipping && $0 == end { skipping = 0; next }
            !skipping { print }
        ' "$profile_write_path" > "$tmp_path"; then
        echo "Could not rewrite shell profile: $profile_path" >&2
        rm -f "$tmp_path"
        return 1
    fi

    if ! mv "$tmp_path" "$profile_write_path"; then
        echo "Could not update shell profile: $profile_path" >&2
        rm -f "$tmp_path"
        return 1
    fi
    echo "Updated the uloop PATH block in $profile_path. Open a new terminal to use it everywhere."
}

write_path_block() {
    profile_path=$1
    path_line=$2
    profile_write_path=$(resolve_profile_write_path "$profile_path")
    case "$profile_write_path" in
        */*)
            profile_dir=${profile_write_path%/*}
            [ -n "$profile_dir" ] || profile_dir=/
            ;;
        *)
            profile_dir=.
            ;;
    esac

    if [ "$profile_dir" != "." ] && [ "$profile_dir" != "/" ]; then
        if ! mkdir -p "$profile_dir"; then
            echo "Could not create shell profile directory: $profile_dir" >&2
            return 1
        fi
    fi

    # Without this check a profile resolving to a device such as /dev/null would
    # count as missing, and appending to it would report a PATH entry that never
    # persisted.
    if [ -e "$profile_write_path" ] && [ ! -f "$profile_write_path" ]; then
        echo "Shell profile is not a regular file: $profile_path" >&2
        return 1
    fi

    if [ -f "$profile_write_path" ]; then
        if ! block_state=$(uloop_path_block_state "$profile_write_path" "$path_line"); then
            echo "Could not read existing shell profile: $profile_path" >&2
            return 1
        fi
    else
        block_state=missing
    fi

    case "$block_state" in
        current)
            echo "The uloop PATH block in $profile_path is already current."
            return 0
            ;;
        unterminated)
            echo "The uloop PATH block in $profile_path has no end line; fix it by hand, then run uloop install again." >&2
            return 1
            ;;
        stale)
            replace_path_block "$profile_path" "$profile_write_path" "$profile_dir" "$path_line"
            return
            ;;
    esac

    # Appending in place keeps the profile's permissions, owner, and inode.
    if ! printf '\n%s\n%s\n%s\n' "$PathBlockStart" "$path_line" "$PathBlockEnd" >> "$profile_write_path"; then
        echo "Could not update shell profile: $profile_path" >&2
        return 1
    fi
    echo "Added $InstallDir to PATH in $profile_path. Open a new terminal to use it everywhere."
}

configure_shell_path() {
    if [ -z "${HOME:-}" ]; then
        echo "Could not resolve HOME for shell PATH setup." >&2
        return 1
    fi

    # A directory the user already put on PATH needs no profile entry; writing
    # one anyway would rewrite their profile on every install and update.
    if path_contains_install_dir; then
        echo "$InstallDir is already on PATH; the shell profile was left unchanged."
        return 0
    fi

    shell_name=$(detect_user_shell_name)
    case "$shell_name" in
        zsh)
            write_path_block "$(detect_zsh_profile_path)" "export PATH=$(quote_for_shell_profile "$InstallDir"):\$PATH"
            ;;
        bash)
            write_path_block "$(detect_bash_profile_path)" "export PATH=$(quote_for_shell_profile "$InstallDir"):\$PATH"
            ;;
        fish)
            write_path_block "$(detect_fish_profile_path)" "fish_add_path --move $(quote_for_shell_profile "$InstallDir")"
            ;;
        *)
            echo "Add this directory to PATH in your shell profile:"
            echo "  $InstallDir"
            return 0
            ;;
    esac
}

infer_npm_prefix_from_uloop_path() {
    command_path=$1
    case "$command_path" in
        */bin/uloop|*/bin/uloop.exe)
            bin_dir=${command_path%/*}
            echo "${bin_dir%/bin}"
            ;;
        *)
            echo ""
            ;;
    esac
}

is_legacy_npm_uloop_path() {
    command_path=$1
    if [ -z "$command_path" ]; then
        return 1
    fi
    if [ "$command_path" = "$ExpectedUloopPath" ]; then
        return 1
    fi
    if [ -L "$command_path" ]; then
        link_target=$(readlink "$command_path" 2>/dev/null || true)
        case "$link_target" in
            *node_modules/uloop-cli*|*node_modules\\uloop-cli*) return 0 ;;
        esac
    fi
    if [ -f "$command_path" ] && grep -F "node_modules/uloop-cli" "$command_path" >/dev/null 2>&1; then
        return 0
    fi
    return 1
}

try_remove_legacy_npm_package() {
    legacy_uloop=$1
    legacy_prefix=""
    if ! is_legacy_npm_uloop_path "$legacy_uloop"; then
        return
    fi
    legacy_prefix=$(infer_npm_prefix_from_uloop_path "$legacy_uloop")
    if [ -z "$legacy_prefix" ]; then
        return
    fi
    if ! command -v npm >/dev/null 2>&1; then
        return
    fi
    if npm uninstall -g --prefix "$legacy_prefix" uloop-cli; then
        if ! is_legacy_npm_uloop_path "$legacy_uloop"; then
            echo "Removed legacy npm package: uloop-cli"
            return
        fi
    fi
}

try_remove_default_legacy_npm_package() {
    if ! command -v npm >/dev/null 2>&1; then
        return
    fi
    default_prefix=$(npm prefix -g 2>/dev/null || true)
    if [ -n "$default_prefix" ]; then
        default_uloop_path="$default_prefix/bin/uloop"
        if [ "$(normalize_path "$default_uloop_path")" = "$(normalize_path "$ExpectedUloopPath")" ]; then
            return
        fi
    fi
    npm uninstall -g uloop-cli >/dev/null 2>&1 || true
}

configure_legacy_cleanup() {
    legacy_uloop=$(command -v uloop 2>/dev/null || true)
    try_remove_legacy_npm_package "$legacy_uloop"
    try_remove_default_legacy_npm_package
}

report_path_shadowing() {
    resolved_uloop=$(command -v uloop 2>/dev/null || true)
    if [ -z "$resolved_uloop" ] || [ "$resolved_uloop" = "$ExpectedUloopPath" ]; then
        return
    fi
    echo "Installed uloop to $ExpectedUloopPath, but PATH resolves uloop to:"
    echo "  $resolved_uloop"
    echo "Move $InstallDir earlier in PATH, or remove the legacy installation if it owns that command."
}

shell_path_status=0
configure_shell_path || shell_path_status=$?
configure_legacy_cleanup
prepend_current_path
report_path_shadowing
exit "$shell_path_status"
