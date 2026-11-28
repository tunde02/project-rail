import json,datetime,statistics as st,collections
S='.'
CUT=datetime.datetime(2026,11,26,5,33,18,tzinfo=datetime.timezone.utc).timestamp()
ORCA0=datetime.datetime(2026,11,24,18,5,tzinfo=datetime.timezone.utc).timestamp()
def iso(s): return datetime.datetime.fromisoformat(s.replace('Z','+00:00')).timestamp()
def era(t): return 'A0' if t<ORCA0 else ('A' if t<CUT else 'B')
def cls(text):
    s=text.lstrip()
    if s.startswith('You are working inside Orca'): return 'dispatch'
    if s.startswith(('[Orca','──── From','[Your SOUL','[You have no skills')): return 'auto'
    if s.startswith(("Name this chat","Generate a short git branch")): return 'house'
    if s.startswith('<task-notification>'): return 'auto'
    if s.startswith('<system-reminder>\n## The user forked'): return 'auto'
    if s=='(세션 시작 전 기록)': return 'auto'
    return 'owner'
cmds=[]
for c in json.load(open('claude_cmds.json',encoding='utf-8')):
    if c['sess'].startswith('f6a48cb9'): continue
    cmds.append(dict(tool='Claude',t=iso(c['ts']),text=c['text'],cls=cls(c['text']),src=c['kind'],
        new=c['inp']+c['cw'],cr=c['cr'],out=c['out'],calls=c['calls']))
# gemini
convs=[o for o in json.load(open('agy_convs.json',encoding='utf-8')) if o['rail']>0]
seenr=set();seenp=set();gcmds=[];orphan=[]
for o in convs:
    ps=[]
    for t,txt in o['prompts']:
        if t is None: continue
        k=(t,txt)
        if k in seenp: continue
        seenp.add(k);d=dict(tool='Gemini',t=t,text=txt,cls=cls(txt),src='agy',new=0,cr=0,out=0,calls=0);ps.append(d);gcmds.append(d)
    allps=sorted([(t,txt) for t,txt in o['prompts'] if t])
    for gn in o['gens']:
        k2=(str(gn['rid']),gn['ts'],gn['inp'],gn['cr'],gn['out'])
        if k2 in seenr: continue
        seenr.add(k2)
        # owner prompt in this conversation preceding gen (may be a duplicate held by another fork)
        tgt=None
        for d in sorted(gcmds,key=lambda d:d['t']):
            if d['t']<=gn['ts'] and (d['t'],d['text']) in set(allps): tgt=d
        if tgt is None: orphan.append(gn);continue
        tgt['new']+=gn['inp'];tgt['cr']+=gn['cr'];tgt['out']+=gn['out'];tgt['calls']+=1
# orphan gens (보조 하위 대화) -> latest gemini cmd before
gs=sorted(gcmds,key=lambda d:d['t'])
for gn in orphan:
    tgt=None
    for d in gs:
        if d['t']<=gn['ts']: tgt=d
    if tgt: tgt['new']+=gn['inp'];tgt['cr']+=gn['cr'];tgt['out']+=gn['out'];tgt['calls']+=1
cmds+=[d for d in gcmds if d['calls']>0 or d['cls']=='owner']
for c in cmds: c['era']=era(c['t']); c['tot']=c['new']+c['cr']+c['out']
json.dump(cmds,open('all_cmds.json','w',encoding='utf-8'),ensure_ascii=False)
M=1e6
def summ(lst,label):
    if not lst: print(label,'없음');return
    tots=[c['tot'] for c in lst];news=[c['new'] for c in lst];outs=[c['out'] for c in lst]
    q=lambda a,p: sorted(a)[min(len(a)-1,int(p*len(a)))]
    print(f"{label:28s} n={len(lst):3d} 합계 {sum(tots)/M:7.1f}M | 명령당 평균 {st.mean(tots)/M:5.2f}M 중앙 {st.median(tots)/M:5.2f}M p90 {q(tots,.9)/M:5.2f}M | 신규입력 평균 {st.mean(news)/1e3:6.0f}K | 출력 평균 {st.mean(outs)/1e3:5.1f}K | 호출 평균 {st.mean([c['calls'] for c in lst]):5.1f}")
names={'A0':'A0 초기 단일(11/24 이전)','A':'A Orca 다중 에이전트','B':'B 단일 앱(1ace131 이후)'}
for e in ['A0','A','B']:
    E=[c for c in cmds if c['era']==e]
    print('=====',names[e])
    tot=sum(c['tot'] for c in E); own=[c for c in E if c['cls']=='owner']
    print(f" 전체 {tot/M:.1f}M (신규입력 {sum(c['new'] for c in E)/M:.1f}M, 캐시읽기 {sum(c['cr'] for c in E)/M:.1f}M, 출력 {sum(c['out'] for c in E)/M:.2f}M)  오너 명령 {len(own)}개 → 오너 명령 1개당 전체 {tot/max(1,len(own))/M:.2f}M, 신규입력 {sum(c['new'] for c in E)/max(1,len(own))/1e3:.0f}K, 출력 {sum(c['out'] for c in E)/max(1,len(own))/1e3:.1f}K")
    for k in ['owner','dispatch','auto','house']:
        for tool in ['Claude','Gemini']:
            L=[c for c in E if c['cls']==k and c['tool']==tool]
            if L: summ(L,f" {k}/{tool}")
    # share by class
    byc=collections.Counter()
    for c in E: byc[c['cls']]+=c['tot']
    print(' 구성비', {k:f"{v/tot*100:.0f}%" for k,v in byc.items()})
    byt=collections.Counter()
    for c in E: byt[c['tool']]+=c['tot']
    print(' 도구비', {k:f"{v/M:.1f}M ({v/tot*100:.0f}%)" for k,v in byt.items()})
