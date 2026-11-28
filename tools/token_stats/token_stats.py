"""토큰 사용량을 명령 단위로 집계해 시기별로 비교한다(docs/TOKEN_EFFICIENCY_PLAN.md 1절).

  python tools/token_stats/token_stats.py
  python tools/token_stats/token_stats.py --exclude-session f6a48cb9 --era A0= --era A=2026-11-24T18:05Z --era B=2026-11-26T05:33:18Z

자료
  Claude Code 세션 로그  ~/.claude/projects/<--claude-glob 에 맞는 폴더>/*.jsonl (+ <세션>/subagents/*.jsonl)
  Antigravity 대화 DB    ~/.gemini/antigravity*/conversations/*.db 중 --project 문자열이 든 대화
명령 하나 = 사용자 프롬프트 하나 + 그 뒤 모든 모델 호출. 포크·복제 대화는 Claude 메시지 ID, Gemini 응답 ID로 한 번만 센다.
Gemini 토큰 필드(생성 단계 메타데이터 9번: 2 새 입력, 5 캐시 읽기, 3 출력)는 값의 연속성으로 해석한 것이다(공식 문서 미확인).

DB 사본과 결과(report.txt, commands.json)는 --out(기본 <저장소>/.checks/token-stats/, 커밋되지 않음)에만 쓴다.
"""
import argparse
import collections
import datetime as dt
import glob
import json
import os
import shutil
import sqlite3
import statistics as st
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pb import field, parse  # noqa: E402

REPO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
UTC = dt.timezone.utc
DEFAULT_ERAS = ['A0=', 'A=2026-11-24T18:05:00Z', 'B=2026-11-26T05:33:18Z']
ERA_NAMES = {'A0': 'Orca 이전 단일', 'A': 'Orca 다중 에이전트', 'B': '단일 앱(1ace131 이후)'}
M = 1e6


def ts_of(s):
    return dt.datetime.fromisoformat(s.replace('Z', '+00:00')).timestamp()


def classify(text):
    s = text.lstrip()
    if s.startswith('You are working inside Orca'):
        return 'dispatch'
    if s.startswith(('[Orca', '──── From', '[Your SOUL', '[You have no skills', '<task-notification>')):
        return 'auto'
    if s.startswith('<system-reminder>\n## The user forked') or s == '(프롬프트 전 기록)':
        return 'auto'
    if s.startswith(('Name this chat', 'Generate a short git branch')):
        return 'house'
    return 'owner'


# ---------- Claude ----------
def claude_prompt(j):
    if j.get('type') != 'user' or j.get('isMeta') or j.get('isSidechain'):
        return None
    c = j['message'].get('content')
    if isinstance(c, str):
        t = c
    else:
        if any(isinstance(b, dict) and b.get('type') == 'tool_result' for b in c):
            return None
        ts = [b.get('text', '') for b in c if isinstance(b, dict) and b.get('type') == 'text']
        if not ts:
            return None
        t = '\n'.join(ts)
    s = t.strip()
    if s.startswith(('<local-command-stdout', '<local-command-caveat', '[Request interrupted')):
        return None
    return s


def collect_claude(globs, exclude):
    base = os.path.expanduser('~/.claude/projects')
    dirs = sorted({d for g in globs for d in glob.glob(os.path.join(base, g)) if os.path.isdir(d)})
    seen, cmds = set(), []
    for d in dirs:
        name = os.path.basename(d)
        kind = 'orchestrator' if 'orca-bots' in name else ('worker' if 'orca-workspaces' in name else 'main')
        for f in glob.glob(os.path.join(d, '*.jsonl')):
            sess = os.path.basename(f)[:-len('.jsonl')]
            if any(sess.startswith(x) for x in exclude):
                continue
            records = []
            for ff, sub in [(f, False)] + [(s, True) for s in glob.glob(os.path.join(f[:-len('.jsonl')], 'subagents', '*.jsonl'))]:
                with open(ff, encoding='utf-8') as fh:
                    for line in fh:
                        try:
                            records.append((json.loads(line), sub))
                        except json.JSONDecodeError:
                            pass
            last = {}  # 스트리밍으로 같은 메시지가 여러 줄 남으므로 마지막 usage를 쓴다
            for j, sub in records:
                if j.get('type') == 'assistant':
                    m = j['message']
                    if m.get('usage') and m.get('model') != '<synthetic>':
                        last[m.get('id')] = (ts_of(j['timestamp']), m['usage'])
            own = sorted((ts_of(j['timestamp']), p) for j, sub in records if not sub and (p := claude_prompt(j)))
            sc = [dict(tool='Claude', t=t, text=p, src=kind, sess=sess, new=0, cr=0, out=0, calls=0) for t, p in own]
            for mid, (t, u) in sorted(last.items(), key=lambda x: x[1][0]):
                if mid in seen:
                    continue
                seen.add(mid)
                tgt = next((c for c in reversed(sc) if c['t'] <= t), None)
                if tgt is None:
                    tgt = dict(tool='Claude', t=t, text='(프롬프트 전 기록)', src=kind, sess=sess, new=0, cr=0, out=0, calls=0)
                    sc.insert(0, tgt)
                tgt['new'] += u.get('input_tokens', 0) + u.get('cache_creation_input_tokens', 0)
                tgt['cr'] += u.get('cache_read_input_tokens', 0)
                tgt['out'] += u.get('output_tokens', 0)
                tgt['calls'] += 1
            cmds += [c for c in sc if c['calls']]
    return cmds


# ---------- Antigravity ----------
def collect_gemini(project, out_dir):
    copy_dir = os.path.join(out_dir, 'agy-copy')
    os.makedirs(copy_dir, exist_ok=True)
    convs = []
    for f in glob.glob(os.path.expanduser('~/.gemini/antigravity*/conversations/*.db')):
        tgt = os.path.join(copy_dir, os.path.basename(f))
        for ext in ('', '-wal', '-shm'):  # 쓰는 중인 DB도 읽도록 WAL까지 복사
            if os.path.exists(f + ext):
                shutil.copy(f + ext, tgt + ext)
            elif os.path.exists(tgt + ext):
                os.remove(tgt + ext)
        try:
            con = sqlite3.connect(tgt)
            rows = con.execute('select step_type, metadata, step_payload from steps order by idx').fetchall()
            con.close()
        except sqlite3.DatabaseError:
            continue
        if not any(project.encode() in (p or b'') for _, _, p in rows):
            continue
        prompts, gens = [], []
        for typ, meta, payload in rows:
            mm = parse(meta) or []
            t = field(field(mm, 1), 1)
            if typ == 14:  # 사용자 입력
                txt = field(field(parse(payload) or [], 19), 2)
                if t:
                    prompts.append((t, txt if isinstance(txt, str) else '?'))
            elif typ == 15:  # 모델 생성
                u = field(mm, 9)
                if isinstance(u, list) and t:
                    gens.append(dict(key=(str(field(u, 11)), t), t=t, new=field(u, 2) or 0, cr=field(u, 5) or 0, out=field(u, 3) or 0))
        convs.append((prompts, gens))
    shutil.rmtree(copy_dir, ignore_errors=True)

    cmds, by_key, seen_gen, orphans = [], {}, set(), []
    for prompts, _ in convs:
        for t, txt in prompts:
            if (t, txt) not in by_key:
                by_key[(t, txt)] = dict(tool='Gemini', t=t, text=txt, src='agy', sess='', new=0, cr=0, out=0, calls=0)
                cmds.append(by_key[(t, txt)])
    for prompts, gens in convs:
        own = sorted(prompts)
        for g in gens:
            if g['key'] in seen_gen:
                continue
            seen_gen.add(g['key'])
            prev = [p for p in own if p[0] <= g['t']]
            if not prev:
                orphans.append(g)
                continue
            c = by_key[prev[-1]]
            for k in ('new', 'cr', 'out'):
                c[k] += g[k]
            c['calls'] += 1
    # 대화 안에 앞선 프롬프트가 없는 보조 호출(제목 생성 등)은 시간상 직전 Gemini 명령에 붙인다
    ordered = sorted(cmds, key=lambda c: c['t'])
    for g in orphans:
        prev = [c for c in ordered if c['t'] <= g['t']]
        if prev:
            for k in ('new', 'cr', 'out'):
                prev[-1][k] += g[k]
            prev[-1]['calls'] += 1
    orphan_tok = sum(g['new'] + g['cr'] + g['out'] for g in orphans)
    return [c for c in cmds if c['calls']], len(orphans), orphan_tok, len(seen_gen)


# ---------- 보고 ----------
def commits_between(a, b):
    args = ['git', '-C', REPO, 'log', '--all', '--no-merges', '--format=%H']
    if a:
        args.append('--since=' + dt.datetime.fromtimestamp(a, UTC).isoformat())
    if b:
        args.append('--until=' + dt.datetime.fromtimestamp(b, UTC).isoformat())
    try:
        return len(set(subprocess.run(args, capture_output=True, text=True, check=True).stdout.split()))
    except (OSError, subprocess.CalledProcessError):
        return None


def report(cmds, eras, orphan_info):
    lines = []
    w = lines.append
    starts = [(n, ts_of(s) if s else None) for n, s in eras]
    bounds = [(n, s, starts[i + 1][1] if i + 1 < len(starts) else None) for i, (n, s) in enumerate(starts)]

    def era_of(t):
        for n, s, e in bounds:
            if (s is None or t >= s) and (e is None or t < e):
                return n
        return None

    for c in cmds:
        c['era'] = era_of(c['t'])
        c['cls'] = classify(c['text'])
        c['tot'] = c['new'] + c['cr'] + c['out']
    w(f"Gemini 보조 호출(대화 안 프롬프트 없음): {orphan_info[0]}건, {orphan_info[1] / M:.2f}M → 직전 Gemini 명령에 귀속")
    w(f"Gemini 고유 생성 {orphan_info[2]}건")
    for n, s, e in bounds:
        E = [c for c in cmds if c['era'] == n]
        if not E:
            continue
        first = s or min(c['t'] for c in E)
        last = e or max(c['t'] for c in E)
        hours = (last - first) / 3600
        tot = sum(c['tot'] for c in E)
        own = [c for c in E if c['cls'] == 'owner']
        commits = commits_between(s, e)
        w('')
        w(f"===== {n} {ERA_NAMES.get(n, '')}  ({dt.datetime.fromtimestamp(first, UTC):%m-%d %H:%M} ~ {dt.datetime.fromtimestamp(last, UTC):%m-%d %H:%M} UTC, {hours:.1f}시간)")
        w(f" 전체 {tot / M:.1f}M = 새 입력 {sum(c['new'] for c in E) / M:.1f}M + 캐시 읽기 {sum(c['cr'] for c in E) / M:.1f}M + 출력 {sum(c['out'] for c in E) / M:.2f}M | 시간당 {tot / M / max(hours, 1e-9):.1f}M")
        if commits:
            w(f" 병합 제외 커밋 {commits}개 → 커밋 1개당 {tot / commits / M:.2f}M")
        w(f" 오너 명령 {len(own)}개 → 오너 명령 1개당 전체 {tot / max(1, len(own)) / M:.2f}M (Orca 화면에서 한 지시는 명령으로 잡히지 않음)")
        for k in ('owner', 'dispatch', 'auto', 'house'):
            for tool in ('Claude', 'Gemini'):
                L = [c for c in E if c['cls'] == k and c['tool'] == tool]
                if not L:
                    continue
                tots = sorted(c['tot'] for c in L)
                p90 = tots[min(len(tots) - 1, int(0.9 * len(tots)))]
                w(f"  {k + '/' + tool:16s} n={len(L):3d} 합계 {sum(tots) / M:6.1f}M | 평균 {st.mean(tots) / M:5.2f}M 중앙 {st.median(tots) / M:5.2f}M p90 {p90 / M:5.2f}M | 출력 평균 {st.mean(c['out'] for c in L) / 1e3:5.1f}K | 호출 평균 {st.mean(c['calls'] for c in L):5.1f}")
        disp = [c for c in E if c['cls'] == 'dispatch']
        if disp:
            w(f"  워커 지시 전체 {len(disp)}건: 평균 {st.mean(c['tot'] for c in disp) / M:.2f}M, 호출 평균 {st.mean(c['calls'] for c in disp):.1f}")
        auto = [c for c in E if c['cls'] == 'auto']
        item = [c for c in auto if c['text'].startswith('[Orca: Item')]
        if auto:
            w(f"  자동 메시지 {len(auto)}건 {sum(c['tot'] for c in auto) / M:.1f}M (그중 [Orca: Item…] 점검 {len(item)}건 {sum(c['tot'] for c in item) / M:.1f}M)")
            if commits:
                w(f"  자동 메시지를 뺀 커밋 1개당 {(tot - sum(c['tot'] for c in auto)) / commits / M:.2f}M")
        share = collections.Counter()
        for c in E:
            share[c['cls']] += c['tot']
        w('  구성비 ' + ', '.join(f"{k} {v / tot * 100:.0f}%" for k, v in share.most_common()))
        tools = collections.Counter()
        for c in E:
            tools[c['tool']] += c['tot']
        w('  도구비 ' + ', '.join(f"{k} {v / M:.1f}M ({v / tot * 100:.0f}%)" for k, v in tools.most_common()))
        if own:
            o = sorted((c['tot'] for c in own), reverse=True)
            w(f"  오너 명령 상위 10% 비중 {sum(o[:max(1, len(o) // 10)]) / sum(o) * 100:.0f}%")
        w('  상위 명령:')
        for c in sorted(E, key=lambda c: -c['tot'])[:5]:
            w(f"   {c['tot'] / M:5.1f}M {c['tool']} {c['cls']} 호출 {c['calls']}회  {c['text'][:50]!r}")
    return '\n'.join(lines)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('--era', action='append', help="'이름=시작(UTC ISO)'. 첫 시기는 시작을 비운다. 기본: " + ' '.join(DEFAULT_ERAS))
    ap.add_argument('--exclude-session', action='append', default=[], help='빼는 Claude 세션 ID 접두어(예: 측정하는 세션 자신)')
    ap.add_argument('--project', default='project-rail', help='Antigravity 대화를 고르는 문자열')
    ap.add_argument('--claude-glob', action='append', help="~/.claude/projects 아래 폴더 glob. 기본: '*project-rail*' '*orca-bots-rail'")
    ap.add_argument('--out', default=os.path.join(REPO, '.checks', 'token-stats'))
    a = ap.parse_args()
    eras = [tuple(e.split('=', 1)) for e in (a.era or DEFAULT_ERAS)]
    os.makedirs(a.out, exist_ok=True)
    claude = collect_claude(a.claude_glob or ['*project-rail*', '*orca-bots-rail'], a.exclude_session)
    gemini, n_orphan, orphan_tok, n_gen = collect_gemini(a.project, a.out)
    cmds = claude + gemini
    text = report(cmds, eras, (n_orphan, orphan_tok, n_gen))
    with open(os.path.join(a.out, 'report.txt'), 'w', encoding='utf-8') as fh:
        fh.write(text + '\n')
    with open(os.path.join(a.out, 'commands.json'), 'w', encoding='utf-8') as fh:
        json.dump(cmds, fh, ensure_ascii=False)
    sys.stdout.reconfigure(encoding='utf-8')
    print(text)
    print(f"\n결과: {os.path.relpath(a.out, REPO)}/report.txt, commands.json")


if __name__ == '__main__':
    main()
