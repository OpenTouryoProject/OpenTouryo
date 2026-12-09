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

/// 汎用 DTO の Dart 版（#573）。使い方は README.md
library;

export 'src/dt_column.dart' show DTColumn, DTValueError, normalizeCell, formatCell, cellEquals;
export 'src/dt_tables.dart' show DTRow, DTTable, DTTables, DTTableBinder, DTRowBinder;
export 'src/dt_type.dart' show DTType, DTRowState;
