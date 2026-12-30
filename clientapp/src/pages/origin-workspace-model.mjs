
export const ORIGIN_HOLD='Chưa xác minh quyền ghi và điều kiện nghiệp vụ. Giữ xem/chuẩn bị nháp; không gửi yêu cầu lưu, xuất kho, thu hồi, duyệt/cấp C/O hoặc hồ sơ xuất chính thức.'
export const LOCAL_NOTICE='Mã lô/C/O, QR và trạng thái là dữ liệu nội bộ; không đồng nghĩa UID quốc gia đã xác minh, chất lượng hàng hóa, hay điều kiện FTA/PSR đạt. Không thay mã nguồn.'
export const validKey=v=>typeof v==='string'&&v.length>0&&v.length<=150&&v===v.trim()&&v!=='new'&&!/[\\/%\u0000-\u001f\u007f]/.test(v)
export const listRows=x=>{if(Array.isArray(x))return x;if(Array.isArray(x?.items))return x.items;throw Error('Nguồn danh sách không hợp lệ.')}
export function settledRows(x){if(x?.status!=='fulfilled')return null;try{return listRows(x.value)}catch{return null}}
const keyFor=t=>t==='lot'?'code':t==='co'?'coNumber':null
export function lookupExact(type,key,rows){const k=keyFor(type);if(!k||!validKey(key))return null;const exact=rows.filter(r=>r?.[k]===key&&Number.isSafeInteger(r.id)&&r.id>0);return exact.length===1?exact[0]:null}
export function exactOwner(type,key,id,d){const k=keyFor(type);if(!k||!validKey(key)||!Number.isSafeInteger(id)||id<=0||d?.id!==id||!validKey(d[k]))return false;return d[k]===key}
export function linkedCo(lot,rows){return rows.filter(c=>c?.lotId===lot.id&&c.lotCode===lot.code)}
export function linkedCustoms(co,rows){return rows.filter(d=>d?.coCertificateId===co.id&&d.coNumber===co.coNumber)}
function known(x){if(typeof x==='number')return Number.isFinite(x)?x:null;if(typeof x==='string'&&/^-?\d+(?:\.\d+)?$/.test(x.trim())&&Number.isFinite(Number(x)))return Number(x);return null}
export const numberKnown=x=>known(x)===null?'—':known(x).toLocaleString('vi-VN',{maximumFractionDigits:2})
export const usdKnown=x=>known(x)===null?'—':'$'+known(x).toLocaleString('en-US',{minimumFractionDigits:2,maximumFractionDigits:2})
export function deriveFob(lot){const unit=known(lot?.fobUnitValue),qty=known(lot?.quantity);return unit!==null&&unit>0&&qty!==null&&qty>0&&Number.isFinite(unit*qty)?Number((unit*qty).toFixed(2)):null}
export function usdFob(lot){return lot?.currency==='USD'?deriveFob(lot):null}
export function currencyKnown(value,currency){return known(value)===null?'—':numberKnown(value)+(typeof currency==='string'&&/^[A-Z]{3}$/.test(currency)?' '+currency:' (chưa rõ đơn vị tiền)')}
export function percentKnown(value){return known(value)===null?'—':numberKnown(value)+'%'}
export function originKind(flag){return flag===true?'VOM (ghi nhận có xuất xứ)':flag===false?'VNM (ghi nhận không xuất xứ)':'Chưa rõ'}
export function rvcPreview(fob,vnm,criterion){const f=known(fob),v=known(vnm);if(criterion!=='RVC'||f===null||f<=0||v===null||v<0||v>f)return null;return (((f-v)/f)*100).toFixed(2)}
const paths=new Set(['/lots','/co-certificates','/glns','/ctes','/customs'])
export async function originRead(p,q={},signal){if(!paths.has(p)&&!/^\/(?:lots|co-certificates)\/[1-9]\d*$/.test(p)&&!/^\/products\/[1-9]\d*\/bom$/.test(p))throw Error('Không thuộc nguồn xem của màn này.');const sp=new URLSearchParams();for(const[k,v] of Object.entries(q||{}))if(v!=null&&String(v).trim())sp.set(k,String(v));const r=await fetch('/api/v1'+p+(sp.size?'?'+sp.toString():''),{method:'GET',cache:'no-store',credentials:'same-origin',redirect:'error',signal,_vcRefreshRetried:true});if(!r.ok)throw Error('Chưa nhận được hồ sơ (HTTP '+r.status+').');return r.json()}


export const detailExportHeld=pathname=>/^\/(?:lots|co)\/[^/]+\/?$/.test(pathname||'')
