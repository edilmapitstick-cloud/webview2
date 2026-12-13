"""Local OCR worker. No network, no image files."""
import sys,json
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from rapidocr_onnxruntime import RapidOCR
engine=RapidOCR(intra_op_num_threads=2,inter_op_num_threads=1,use_cls=False)
found,_=engine(sys.stdin.buffer.read())
out=[]
for box,text,score in found or []:
    x,y=zip(*box)
    out.append((round(min(x)),round(sum(y)/4),text,round(score,3)))
print(json.dumps(out,ensure_ascii=True))
