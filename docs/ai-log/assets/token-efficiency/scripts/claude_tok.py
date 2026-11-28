import json,glob,os,re,collections,sys
os.chdir(os.path.expanduser('~/.claude/projects'))
dirs=['C--Users-JSH--orca-bots-rail','C--Users-JSH-Documents-Workspace-project-rail']+glob.glob('C--Users-JSH-orca-workspaces-project-rail-*')
def kind(d):
    if 'orca-bots' in d: return 'orchestrator'
    if 'orca-workspaces' in d: return 'worker'
    return 'main'
def prompt_text(j):
    if j.get('type')!='user' or j.get('isMeta') or j.get('isSidechain'): return None
    c=j['message'].get('content')
    if isinstance(c,str): t=c
    else:
        ts=[b.get('text','') for b in c if isinstance(b,dict) and b.get('type')=='text']
        if not ts or any(isinstance(b,dict) and b.get('type')=='tool_result' for b in c): return None
        t='\n'.join(ts)
    s=t.strip()
    if s.startswith('<local-command-stdout') or s.startswith('<local-command-caveat') or s.startswith('[Request interrupted'): return None
    return s
seen=set();cmds=[]  # each: dict
usage_recs=[]
for d in dirs:
    for f in glob.glob(d+'/*.jsonl'):
        sess=os.path.basename(f)[:-5]
        subs=glob.glob(f[:-6]+'/subagents/*.jsonl')
        lines=[]
        for ff,issub in [(f,False)]+[(s,True) for s in subs]:
            for l in open(ff,encoding='utf-8'):
                try:j=json.loads(l)
                except:continue
                lines.append((j,issub))
        # last usage per message id
        last={}
        for j,issub in lines:
            if j.get('type')=='assistant':
                m=j['message'];u=m.get('usage')
                if not u or m.get('model')=='<synthetic>':continue
                last[m.get('id')]=(j['timestamp'],u,m.get('model'),issub)
        prompts=sorted([(j['timestamp'],prompt_text(j)) for j,s in lines if not s and prompt_text(j)])
        cur=[]
        for p in prompts:
            cur.append(dict(ts=p[0],text=p[1],sess=sess,kind=kind(d),dir=d,inp=0,cw=0,cr=0,out=0,calls=0,subcalls=0,models=collections.Counter()))
        for mid,(ts,u,model,issub) in last.items():
            if mid in seen: continue
            seen.add(mid)
            # find command
            c=None
            for x in cur:
                if x['ts']<=ts: c=x
            if c is None:
                c=dict(ts=ts,text='(세션 시작 전 기록)',sess=sess,kind=kind(d),dir=d,inp=0,cw=0,cr=0,out=0,calls=0,subcalls=0,models=collections.Counter());cur.insert(0,c)
            c['inp']+=u.get('input_tokens',0);c['cw']+=u.get('cache_creation_input_tokens',0);c['cr']+=u.get('cache_read_input_tokens',0);c['out']+=u.get('output_tokens',0)
            c['calls']+=1;c['subcalls']+=issub;c['models'][model]+=1
        cmds+=[x for x in cur if x['calls']>0]
for c in cmds: c['models']=dict(c['models'])
json.dump(cmds,open(sys.argv[1],'w',encoding='utf-8'),ensure_ascii=False)
print(len(cmds))
