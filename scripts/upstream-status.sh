#!/usr/bin/env bash
# 只读的上游同步辅助: 比较子模块当前提交与目标提交, 列出需要关注的变化. 从仓库根目录运行.
# 用法: scripts/upstream-status.sh [<ref>]   (默认 origin/HEAD)
set -euo pipefail

cd "$(dirname "$0")/.."

git -C upstream fetch --quiet origin

OLD=$(git -C upstream rev-parse HEAD)
NEW=$(git -C upstream rev-parse "${1:-origin/HEAD}")

echo "== 上游: ${OLD:0:9} -> ${NEW:0:9} ($(git -C upstream rev-list --count "$OLD..$NEW") 个新提交)"

echo
echo "== 被 Linux 实现替换的上游文件"
mapfile -t shadowed < <(rg -o --no-filename 'Compile Remove="\$\(UpstreamSrc\)([^"]+)"' -r '$1' src/*/*.csproj | sort -u)
for file in "${shadowed[@]}"; do
    diff=$(git -C upstream diff --stat "$OLD" "$NEW" -- "src/$file")
    if [[ -n "$diff" ]]; then
        echo "  $file: 需要移植到 Linux 替换实现"
        echo "$diff" | sed 's/^/      /'
    else
        echo "  $file: 无变化"
    fi
done

# 打印 csproj ($1, "-" 为标准输入) 中的 PackageReference 名称与 ProjectReference 文件名 (不含扩展名), 排序去重
references() {
    rg -o --no-filename '<(PackageReference|ProjectReference) Include="([^"]+)"' -r '$1 $2' "$1" \
        | sed -E 's#^ProjectReference .*[/\\]([^/\\]+)\.csproj$#ProjectReference \1#' \
        | sort -u
}

echo
echo "== 包/项目引用差异 (< 上游, > 本仓库)"
drift=0
for overlay in src/*/*.csproj; do
    project=$(basename "$overlay" .csproj)
    git -C upstream cat-file -e "$NEW:src/$project/$project.csproj" 2>/dev/null || continue

    upstream_refs=$(git -C upstream show "$NEW:src/$project/$project.csproj" | references - \
        | grep -Ev '^PackageReference (DailyRoutines\.CodeAnalysis|AdysTech\.CredentialManager)$' || true)
    overlay_refs=$(references "$overlay" \
        | grep -Ev '^(PackageReference KeySharp|ProjectReference XIVLauncher\.Linux)$' || true)

    if ! result=$(diff <(echo "$upstream_refs") <(echo "$overlay_refs")); then
        drift=1
        echo "  $project:"
        echo "$result" | grep -E '^[<>]' | sed 's/^/      /'
    fi
done
[[ $drift -eq 0 ]] && echo "  无差异"

echo
echo "== 本仓库没有对应覆盖项目的上游新项目"
found=0
while read -r dir; do
    name=$(basename "$dir")
    case " XIVLauncher XIVLauncher.VCDIFFShim XIVLauncher.XdeltaShim ApkalluCaller " in
        *" $name "*) continue ;;
    esac
    [[ -f "src/$name/$name.csproj" ]] && continue
    echo "  $name"
    found=1
done < <(git -C upstream ls-tree -d --name-only "$NEW" src/)
[[ $found -eq 0 ]] && echo "  无"

echo
echo "== 可能需要更新兼容头或 Linux 运行器的变化"
changes=$(git -C upstream diff --stat "$OLD" "$NEW" -- \
    src/XIVLauncher.XdeltaShim/src \
    src/XIVLauncher.Dalamud/DalamudInjectorArgs.cs \
    src/XIVLauncher.Application/GameLaunch/GameLaunchUseCase.cs)
if [[ -n "$changes" ]]; then
    echo "$changes" | sed 's/^/  /'
else
    echo "  无"
fi
