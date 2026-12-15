# Daily Vocab Popup — Domain Model & Architecture Decisions

## Glossary (Domain Terms)
- **Daily Batch (`today_word_ids`)**: ชุดคำศัพท์ประจำรอบ/ประจำวัน จำนวนเท่ากับ `words_per_day` (เช่น 10 คำ) ที่ผู้ใช้สามารถเลื่อนอ่านได้ (`1 / 10` ถึง `10 / 10`)
- **Read Today (`today_read_ids`)**: รายการคำในชุดปัจจุบันที่ผู้ใช้ติ๊ก `อ่านแล้ว`
- **Review Queue (`review_queue_ids`)**: คิวคำศัพท์ที่ผู้ใช้ตอบผิดในแบบทดสอบ จะถูกนำไปผสมในชุดถัดไปอัตโนมัติ จนกว่าจะตอบถูกในแบบทดสอบ
- **Quiz Passed (`quiz_passed_ids`)**: รายการคำในชุดปัจจุบันที่ผู้ใช้สอบตอบถูกแล้ว
- **Start New Batch (`เริ่มชุดใหม่`)**: การขึ้นชุดคำศัพท์ใหม่ทันทีโดยไม่ต้องรอวันถัดไป
- **Inline Word Lookup**: การคลิกคำศัพท์ใดๆ ภายในประโยคตัวอย่างภาษาอังกฤษเพื่อดูคำอ่านและคำแปลภาษาไทยแบบ Popover

## Architecture Decision Records (ADRs)

### ADR-001: Missed Words Carry Over via Review Queue
- **Decision**: คำที่ตอบผิดในแบบทดสอบจะถูกเพิ่มเข้า `review_queue_ids` และเมื่อตอบถูกจะถูกลบออกจาก `review_queue_ids`
- **Behavior**: เมื่อสร้างชุดคำศัพท์ใหม่ (`Start-NewDailyBatch` หรือขึ้นวันใหม่) ระบบจะดึงคำจาก `review_queue_ids` มาใส่ใน `today_word_ids` ก่อน แล้วค่อยสุ่มคำที่ยังไม่อ่านมาเติมให้ครบ `words_per_day`

### ADR-002: Gated "เริ่มชุดใหม่" (Start New Batch)
- **Decision**: ปุ่ม `เริ่มชุดใหม่` จะเปิดให้กดได้ก็ต่อเมื่อครบทั้ง 2 เงื่อนไข:
  1. กด `อ่านแล้ว` ครบทุกคำในชุดปัจจุบัน (`today_read_ids.Count >= today_word_ids.Count`)
  2. ทำแบบทดสอบจนตอบถูกครบทุกคำในชุดปัจจุบัน (`quiz_passed_ids` ครอบคลุม `today_word_ids` ทั้งหมด)

### ADR-003: Two-Step Quiz Confirmation & Immediate Feedback
- **Decision**: ในหน้าแบบทดสอบ ผู้ใช้สามารถคลิกเปลี่ยนตัวเลือกได้อิสระ (ไฮไลต์สีฟ้า) ก่อนกดปุ่ม `ยืนยันคำตอบ`
- **Behavior**: หลังกด `ยืนยันคำตอบ` ระบบจะแสดงผลสีเขียว (ถูก) / สีแดง (ผิด) ทันที พร้อมอัปเดตตัวนับคะแนนสด (`ถูก / ผิด`) และหน้าสรุปคะแนนสุดท้ายจะเน้นคำที่ตอบผิดพร้อมคำแปลภาษาไทยที่ถูกต้อง รวมถึงปุ่ม `สอบซ้ำเฉพาะคำที่ผิด`

### ADR-004: Click-to-Translate Any Word in Example Sentence
- **Decision**: ทุกคำภาษาอังกฤษในประโยคตัวอย่างสามารถชี้เมาส์เพื่อไฮไลต์และคลิก 1 ครั้งเพื่อเปิดกล่องคำแปลขนาดกะทัดรัด (Word Popover)
- **Behavior**: ค้นหาคำจากคลัง 4,000 คำในเครื่องก่อน (รองรับการตัดรูปผัน `s/es/ed/ing`) หากไม่พบจึงเรียกแปลคำเดี่ยวผ่าน MyMemory API แบบ Async พร้อมแคชลง `word_cache.json` และมีปุ่มฟังเสียงใน Popover
