"use strict";(()=>{var g="cinerush_access_token",u="cinerush_refresh_token",d=null;function m(t){try{return window.sessionStorage.getItem(t)??window.localStorage.getItem(t)}catch{return null}}function w(t){try{window.sessionStorage.setItem(g,t.accessToken),window.sessionStorage.setItem(u,t.refreshToken)}catch{}}function R(){try{window.sessionStorage.removeItem(g),window.sessionStorage.removeItem(u),window.localStorage.removeItem(g),window.localStorage.removeItem(u)}catch{}}async function C(){let t=m(u);return t?(d||(d=(async()=>{try{let e=await fetch("/api/v1/auth/refresh",{method:"POST",headers:{"Content-Type":"application/json"},credentials:"same-origin",body:JSON.stringify({refreshToken:t})});if(!e.ok)return R(),!1;let n=await e.json();return w(n),!0}catch{return!1}finally{d=null}})()),d):!1}async function S(t){if(t.status===204)return{ok:!0,status:204};let e;try{e=await t.json()}catch{e=void 0}if(t.ok)return{ok:!0,status:t.status,data:e};let n=e??{};return{ok:!1,status:t.status,error:{status:t.status,title:n.title,detail:n.detail,errorCode:n.errorCode,traceId:n.traceId,errors:n.errors}}}async function h(t,e={}){let n=async()=>{let s={Accept:"application/json",...e.headers??{}};e.body!==void 0&&!s["Content-Type"]&&(s["Content-Type"]="application/json");let r=m(g);return r&&!s.Authorization&&(s.Authorization=`Bearer ${r}`),fetch(t,{method:e.method??"GET",headers:s,credentials:"same-origin",body:e.body!==void 0?JSON.stringify(e.body):void 0,signal:e.signal})};try{let s=await n();return s.status===401&&m(u)&&await C()&&(s=await n()),S(s)}catch{return{ok:!1,status:0,error:{status:0,errorCode:"NETWORK_ERROR",detail:"Kh\xF4ng th\u1EC3 k\u1EBFt n\u1ED1i \u0111\u1EBFn m\xE1y ch\u1EE7. Vui l\xF2ng ki\u1EC3m tra m\u1EA1ng v\xE0 th\u1EED l\u1EA1i."}}}}function b(t,e=6,n){let s=new URLSearchParams({q:t,limit:String(e)});return h(`/api/v1/movies/suggest?${s.toString()}`,{method:"GET",signal:n})}function v(t,e){let n=new URLSearchParams;return n.set("cursor",t.cursor),n.set("pageSize",String(t.pageSize??12)),t.status&&n.set("status",t.status),t.search&&n.set("search",t.search),t.genre&&n.set("genre",t.genre),t.ratingLabel&&n.set("ratingLabel",t.ratingLabel),t.language&&n.set("language",t.language),t.format&&n.set("format",t.format),h(`/api/v1/movies/cursor?${n.toString()}`,{method:"GET",signal:e})}var I=new Intl.NumberFormat("vi-VN");function l(t){return t.replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;").replace(/"/g,"&quot;").replace(/'/g,"&#39;")}function y(t,e,n="info",s=6e3){let r=document.getElementById("realtimeToastContainer");if(!r)return;let o=n==="success"?"text-bg-success":n==="danger"?"text-bg-danger":n==="warning"?"text-bg-warning":"text-bg-dark border border-secondary",c=document.createElement("div");c.className=`toast align-items-center ${o} border-0 show mb-2 shadow`,c.setAttribute("role","status"),c.setAttribute("aria-live","polite"),c.innerHTML=`
    <div class="d-flex">
      <div class="toast-body small">
        <div class="fw-semibold">${l(t)}</div>
        <div>${l(e)}</div>
      </div>
      <button type="button" class="btn-close ${n==="warning"?"":"btn-close-white"} me-2 m-auto" aria-label="\u0110\xF3ng th\xF4ng b\xE1o"></button>
    </div>
  `,c.querySelector("button")?.addEventListener("click",()=>c.remove()),r.appendChild(c),window.setTimeout(()=>c.remove(),s)}function E(t){switch((t||"P").trim().toUpperCase()){case"K":return"cr-age-k";case"T13":case"C13":return"cr-age-t13";case"T16":case"C16":return"cr-age-t16";case"T18":case"C18":return"cr-age-t18";default:return"cr-age-p"}}function D(t){let e=t.status==="ComingSoon"||t.status===1,n=t.genres.length>0?t.genres.join(" \xB7 "):"\u0110i\u1EC7n \u1EA3nh",s=t.format?`<span class="badge text-bg-dark bg-opacity-75 fw-semibold">${l(t.format)}</span>`:"",r=t.posterUrl?`<img src="${l(t.posterUrl)}" alt="Poster phim ${l(t.title)}" loading="lazy" decoding="async" />`:`<div class="cr-poster-fallback">
         <div class="fw-bold fs-6 px-2">${l(t.title)}</div>
         <div class="small text-secondary mt-1">${t.durationMinutes} ph\xFAt</div>
       </div>`,o=t.releaseDate.split("-"),c=o.length===3?`${o[2]}/${o[1]}/${o[0]}`:t.releaseDate;return`
    <div class="col">
      <article class="cr-movie-card">
        <div class="cr-movie-poster-wrap">
          ${r}
          <div class="position-absolute top-0 start-0 p-2 d-flex gap-1">
            <span class="cr-age-badge ${E(t.ratingLabel)}">${l(t.ratingLabel)}</span>
            ${s}
          </div>
          ${e?'<span class="badge text-bg-info position-absolute top-0 end-0 m-2 fw-semibold">S\u1EAFp chi\u1EBFu</span>':""}
          <div class="cr-movie-overlay">
            <a href="/phim/${encodeURIComponent(t.slug)}" class="btn btn-brand btn-sm w-100 cr-touch">
              ${e?"Xem th\xF4ng tin":"Mua v\xE9 ngay"}
            </a>
          </div>
        </div>
        <div class="cr-movie-body">
          <h3 class="cr-movie-title">
            <a href="/phim/${encodeURIComponent(t.slug)}">${l(t.title)}</a>
          </h3>
          <div class="small text-secondary mb-1 text-truncate">${l(n)}</div>
          <div class="small text-secondary mb-3 d-flex align-items-center justify-content-between">
            <span>${t.durationMinutes} ph\xFAt</span>
            <span>Kh\u1EDFi chi\u1EBFu ${l(c)}</span>
          </div>
          <a href="/phim/${encodeURIComponent(t.slug)}" class="btn ${e?"btn-outline-secondary":"btn-outline-primary"} btn-sm mt-auto cr-touch">
            ${e?"Chi ti\u1EBFt phim":"Xem l\u1ECBch chi\u1EBFu"}
          </a>
        </div>
      </article>
    </div>
  `}function A(){let t=document.getElementById("movieSearchInput"),e=document.getElementById("movieSuggestList");if(!t||!e)return;let n=null,s=null,r=-1,o=[];function c(){e.classList.add("d-none"),e.innerHTML="",t.setAttribute("aria-expanded","false"),r=-1,o=[]}function f(){Array.from(e.querySelectorAll(".cr-suggest-item")).forEach((a,p)=>{a.classList.toggle("is-active",p===r),a.setAttribute("aria-selected",String(p===r))})}function T(i){if(o=i,r=-1,i.length===0){c();return}e.innerHTML=i.map(a=>`
      <a href="/phim/${encodeURIComponent(a.slug)}" class="cr-suggest-item" role="option" aria-selected="false">
        <div class="flex-grow-1 min-w-0">
          <div class="fw-semibold text-truncate">${l(a.title)}</div>
          <div class="small text-secondary">${l(a.format)} &bull; ${a.durationMinutes} ph\xFAt</div>
        </div>
        <span class="cr-age-badge ${E(a.ratingLabel)}">${l(a.ratingLabel)}</span>
      </a>`).join(""),e.classList.remove("d-none"),t.setAttribute("aria-expanded","true")}t.addEventListener("input",()=>{let i=t.value.trim();if(n!==null&&window.clearTimeout(n),s&&s.abort(),i.length<2){c();return}n=window.setTimeout(async()=>{s=new AbortController;let a=await b(i,6,s.signal);a.ok&&a.data&&T(a.data)},220)}),t.addEventListener("keydown",i=>{if(!(e.classList.contains("d-none")||o.length===0))if(i.key==="ArrowDown")i.preventDefault(),r=(r+1)%o.length,f();else if(i.key==="ArrowUp")i.preventDefault(),r=(r-1+o.length)%o.length,f();else if(i.key==="Enter"&&r>=0){i.preventDefault();let a=o[r];a&&(window.location.href=`/phim/${encodeURIComponent(a.slug)}`)}else i.key==="Escape"&&c()}),document.addEventListener("click",i=>{i.target instanceof Node&&!t.contains(i.target)&&!e.contains(i.target)&&c()})}function M(){let t=document.getElementById("btnLoadMoreMovies"),e=document.getElementById("moviesGrid");!t||!e||t.addEventListener("click",async()=>{let n=t.dataset.nextCursor??"";if(!n)return;t.disabled=!0;let s=t.textContent??"Xem th\xEAm phim";t.textContent="\u0110ang t\u1EA3i th\xEAm...";let r=await v({cursor:n,status:t.dataset.status||void 0,search:t.dataset.search||void 0,genre:t.dataset.genre||void 0,ratingLabel:t.dataset.rating||void 0,language:t.dataset.language||void 0,format:t.dataset.format||void 0,pageSize:12});if(!r.ok||!r.data){t.disabled=!1,t.textContent=s,y("Kh\xF4ng th\u1EC3 t\u1EA3i th\xEAm phim","Vui l\xF2ng th\u1EED l\u1EA1i sau \xEDt gi\xE2y.","warning");return}for(let o of r.data.items)e.insertAdjacentHTML("beforeend",D(o));r.data.hasMore&&r.data.nextCursor?(t.dataset.nextCursor=r.data.nextCursor,t.disabled=!1,t.textContent=s):t.remove()})}document.addEventListener("DOMContentLoaded",()=>{A(),M()});})();
//# sourceMappingURL=moviesCatalog.js.map
