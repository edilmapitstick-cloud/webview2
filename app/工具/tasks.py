"""Background tasks. Each page owns its WebView process; no listening port."""
import json,time,hashlib,re,sys,os,uuid
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
from session import Input
from attachments import fetch

def write(path,obj):
    tmp=path.with_suffix('.'+uuid.uuid4().hex+'.tmp')
    try:
        tmp.write_text(json.dumps(obj,ensure_ascii=False,indent=2),'utf8')
        tmp.replace(path)
    finally:tmp.unlink(missing_ok=True)
def say(obj):
    print(json.dumps(obj,ensure_ascii=False),flush=True)
def brief(data):
    return {k:v for k,v in data.items() if k not in ('content','ocr')}

class Page:
    def __init__(self,url,folder,ocr=False):
        self.folder=Path(folder)
        self.ocr=ocr
        self.number=0
        self.links=set()
        self.data=None
        self.web=Input({'home':'--home','test':'--test'}.get(url,url))
    def close(self): self.web.close()
    def __enter__(self):return self
    def __exit__(self,*a):self.close()
    def frame(self,**cmd):
        if self.number>=500:raise RuntimeError('本会话已达到 500 帧')
        download=cmd.get('action')=='download'
        if download:
            url=cmd.get('url')
            if url not in self.links:raise ValueError('请先读取页面，再指定其中的附件链接')
            cmd=dict(token=cmd.get('token'),action='view')
        data,img=self.web.frame(**cmd)
        self.number+=1
        self.folder.mkdir(parents=True,exist_ok=True)
        base=self.folder/f'{self.number:02}'
        data['image']=str(base.with_suffix('.png'))
        data['record']=str(base.with_suffix('.json'))
        Path(data['image']).write_bytes(img)
        try:
            if download:
                if self.data['url']!=data['url']:raise ValueError('页面已变化，请重新读取链接')
                data['attachment']=fetch(data['url'],url,self.folder/'附件')
                data['result']='download'
            if self.ocr:
                from ocr import detect
                try:data['ocr']=detect(img)
                except Exception as e:
                    data['ocr_error']=str(e)
                    raise RuntimeError('OCR 失败，已保留截图与页面信息。'+str(e)) from e
        except Exception as e:
            data.update(error=str(e),result='failed')
            raise
        finally:
            if data['result']=='read':self.links={x['url'] for x in data['content']['links']}
            elif not download:self.links.clear()
            self.data=data
            write(base.with_suffix('.json'),data)
        return data
    def step(self,action,**opts):
        data=self.frame(token=self.web.token,action=action,**opts)
        if data['result']!=action:raise RuntimeError(data['result'])
        return data.get('content')

def serve(out):
    pages={}
    try:
        for line in sys.stdin:
            if not line.strip():continue
            if line.strip()=='quit':break
            name=None
            try:
                cmd=json.loads(line)
                name=cmd.pop('session',None)
                op=cmd.get('action')
                if op=='list':
                    say({'sessions':list(pages)});continue
                if not isinstance(name,str) or not re.fullmatch(r'[A-Za-z0-9_-]{1,40}',name):raise ValueError('无效会话名')
                if op=='open':
                    if name in pages or len(pages)>=6:raise ValueError('会话名已使用或窗口已满')
                    page=Page(cmd['url'],out/(name+'-'+uuid.uuid4().hex[:8]),cmd.get('ocr',False))
                    try:data=page.frame()
                    except Exception:page.close();raise
                    pages[name]=page
                elif op=='close':
                    pages.pop(name).close();say({'closed':name});continue
                else:
                    page=pages[name]
                    if not cmd.get('token'):raise ValueError('缺少当前会话最新 token')
                    data=page.frame(**cmd)
                say(dict(session=name,**brief(data)))
            except Exception as e:
                info={'session':name,'error':str(e)}
                if isinstance(name,str) and name in pages:
                    page=pages[name]
                    if page.web.proc.poll() is not None:
                        pages.pop(name).close();info['closed']=True
                    elif page.data:info['last']=brief(page.data)
                say(info)
    finally:
        for p in pages.values():p.close()

def batch(plan,out,resume=False):
    config=json.loads(Path(plan).read_text('utf-8-sig'))
    jobs=config['jobs']
    if not isinstance(jobs,list) or not jobs:raise ValueError('缺少 jobs 数组')
    # The index and task content identify the checkpoint. No automatic form submission.
    workers=max(1,min(3,int(config.get('workers',2))))
    def run(i,job):
        key=hashlib.sha256(json.dumps(job,sort_keys=True,ensure_ascii=False).encode()).hexdigest()
        folder=out/(f'{i:03}-'+key[:12])
        folder.mkdir(exist_ok=True)
        checkpoint=folder/'result.json'
        if resume and checkpoint.is_file():
            last=json.loads(checkpoint.read_text('utf8'))
            if last.get('ok') and last.get('key')==key:return dict(last,reused=True)
        attempt=folder/uuid.uuid4().hex[:10]
        state=dict(index=i,key=key,ok=False,folder=str(attempt),results=[])
        try:
            attempt.mkdir()
            if not isinstance(job,dict):raise ValueError('任务应为对象')
            mode=job.get('mode','read')
            if mode not in ('read','suggest'):raise ValueError('仅支持 read 和 suggest')
            words=job.get('keywords',[]) if mode=='suggest' else ['']
            if not isinstance(words,list) or not words or len(words)>100 or any(not isinstance(w,str) or not w.strip() for w in words if mode=='suggest'):
                raise ValueError('suggest 每组需 1–100 个关键词')
            with Page(job['url'],attempt,job.get('ocr',False)) as page:
                page.frame()
                if job.get('wait'):page.step('wait',**job['wait'])
                for k,word in enumerate(words):
                    part=folder/f'word-{k:03}.json'
                    if mode=='suggest' and resume and part.is_file():
                        state['results'].append(json.loads(part.read_text('utf8')));continue
                    if mode=='suggest':
                        field=job['input'];sel=job['options']
                        if k:time.sleep(max(1,min(60,float(job.get('interval',2)))))
                        page.step('clear',selector=field)
                        if k:time.sleep(.35)
                        page.step('fill',selector=field,text=word)
                        page.step('wait',selector=sel,contains=word,timeout=job.get('timeout',8))
                        r=page.step('read',selector=sel)
                        terms=list(dict.fromkeys(''.join(e['text'].splitlines()).strip() for e in r['matches'] if word in e['text']))
                        if not terms:raise RuntimeError('结果与关键词不符，请核对截图')
                        entry=dict(keyword=word,terms=terms,record=page.data['record'])
                        write(part,entry)
                    else:
                        r=page.step('read',selector=job.get('selector'))
                        entry=dict(title=r['title'],record=page.data['record'],attachments=[])
                        state['results'].append(entry)
                        for url in job.get('downloads',[]):
                            page.step('download',url=url)
                            entry['attachments'].append(page.data['attachment'])
                        continue
                    state['results'].append(entry)
            state['ok']=True
        except Exception as e:state['error']=str(e)
        write(checkpoint,state)
        return state
    results={}
    with ThreadPoolExecutor(max_workers=workers) as executor:
        futures={executor.submit(run,i,job):i for i,job in enumerate(jobs,1)}
        for f in as_completed(futures):
            i=futures[f]
            try:results[i]=f.result()
            except Exception as e:results[i]=dict(index=i,ok=False,error=str(e))
            write(out/'summary.json',[results[k] for k in sorted(results)])
            say({k:v for k,v in results[i].items() if k not in ('results','key')})
    return all(item['ok'] for item in results.values())
