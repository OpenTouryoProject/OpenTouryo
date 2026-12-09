// Apache License
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

import { createRoot } from 'react-dom/client'
import App from './App.tsx'

// **StrictMode にしない。** 開発時に effect が 2 回走ると、戻り（signinRedirectCallback）が同じ code・state を 2 回使い、2 回目が失敗する
createRoot(document.getElementById('root')!).render(<App />)
